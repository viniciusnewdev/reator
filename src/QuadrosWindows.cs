using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

// FPS do programa em primeiro plano em qualquer placa: o Windows avisa cada quadro entregue (ETW) e aqui só se conta.
// Não abre nem altera o jogo. O Windows só deixa administradores e o grupo "Usuários de log de desempenho" escutarem.
class QuadrosWindows
{
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTraceW(out ulong sessao, string nome, IntPtr prop);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTraceW(ulong sessao, string nome, IntPtr prop, int comando);
    [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong sessao, ref Guid fonte, int comando, byte nivel, ulong algum, ulong todos, int espera, IntPtr param);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern ulong OpenTraceW(IntPtr arquivo);
    [DllImport("advapi32.dll")] static extern int ProcessTrace([In] ulong[] h, int n, IntPtr de, IntPtr ate);
    [DllImport("advapi32.dll")] static extern int CloseTrace(ulong h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    delegate void Evento(IntPtr registro);

    // DirectX 10 a 12, DirectX 9 e, para Vulkan e OpenGL, o núcleo gráfico do Windows.
    static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), D3d9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9"),
                         Nucleo = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");

    readonly string nome;
    readonly object trava = new object();
    readonly int[] quantos = new int[2];      // 0 = DirectX, 1 = núcleo
    readonly long[] primeiro = new long[2], ultimo = new long[2];
    Evento aoChegar;                          // guardado para o coletor de lixo não levar
    ulong sessao;
    int alvo, valor = -1, vazias;
    volatile int[] familia = new int[0];      // o programa da frente e, se for um jogo web, quem desenha por ele

    public bool SemPermissao { get; private set; }

    public QuadrosWindows(string nome)
    {
        this.nome = nome;
        AppDomain.CurrentDomain.ProcessExit += delegate { Parar(); };
    }

    IntPtr Propriedades()
    {
        const int Base = 120, Total = Base + 512;
        IntPtr p = Marshal.AllocHGlobal(Total);
        for (int i = 0; i < Total; i += 8) Marshal.WriteInt64(p, i, 0);
        Marshal.WriteInt32(p, 0, Total);
        Marshal.WriteInt32(p, 40, 1);         // relógio de precisão
        Marshal.WriteInt32(p, 44, 0x20000);
        Marshal.WriteInt32(p, 48, 16);        // KB por bloco: são poucos avisos
        Marshal.WriteInt32(p, 64, 0x100);     // tempo real, sem arquivo
        Marshal.WriteInt32(p, 68, 1);         // entrega a cada segundo
        Marshal.WriteInt32(p, 116, Base);
        return p;
    }

    void Iniciar()
    {
        Encerrar();                           // sobra de um fechamento forçado
        IntPtr p = Propriedades();
        int erro = StartTraceW(out sessao, nome, p);
        Marshal.FreeHGlobal(p);
        if (erro != 0) { sessao = 0; SemPermissao = true; return; }
        bool algum = Escutar(Dxgi, 0x2, 42, 55) | Escutar(D3d9, 0x2, 1) | Escutar(Nucleo, 0x8000000, 184);
        if (!algum) { Parar(); SemPermissao = true; return; }

        aoChegar = Contar;
        IntPtr arq = Marshal.AllocHGlobal(448), n = Marshal.StringToHGlobalUni(nome);
        for (int i = 0; i < 448; i += 8) Marshal.WriteInt64(arq, i, 0);
        Marshal.WriteIntPtr(arq, 8, n);
        Marshal.WriteInt32(arq, 28, 0x10000100);
        Marshal.WriteIntPtr(arq, 424, Marshal.GetFunctionPointerForDelegate(aoChegar));
        ulong leitura = OpenTraceW(arq);
        Marshal.FreeHGlobal(arq); Marshal.FreeHGlobal(n);
        if (leitura == ulong.MaxValue) { Parar(); SemPermissao = true; return; }
        new Thread(delegate() { ProcessTrace(new[] { leitura }, 1, IntPtr.Zero, IntPtr.Zero); CloseTrace(leitura); }) { IsBackground = true, Name = "quadros" }.Start();
    }

    // Pede só os avisos de "quadro entregue"; o resto o Windows descarta antes de chegar aqui.
    bool Escutar(Guid fonte, ulong assunto, params short[] ids)
    {
        IntPtr lista = Marshal.AllocHGlobal(4 + 2 * ids.Length), filtro = Marshal.AllocHGlobal(16), param = Marshal.AllocHGlobal(48);
        Marshal.WriteInt16(lista, 0, 1); Marshal.WriteInt16(lista, 2, (short)ids.Length);
        for (int i = 0; i < ids.Length; i++) Marshal.WriteInt16(lista, 4 + 2 * i, ids[i]);
        Marshal.WriteInt64(filtro, 0, lista.ToInt64()); Marshal.WriteInt32(filtro, 8, 4 + 2 * ids.Length); Marshal.WriteInt32(filtro, 12, unchecked((int)0x80000200));
        for (int i = 0; i < 48; i += 8) Marshal.WriteInt64(param, i, 0);
        Marshal.WriteInt32(param, 0, 2); Marshal.WriteIntPtr(param, 32, filtro); Marshal.WriteInt32(param, 40, 1);
        int erro = EnableTraceEx2(sessao, ref fonte, 1, 5, assunto, 0, 0, param);
        Marshal.FreeHGlobal(param); Marshal.FreeHGlobal(filtro); Marshal.FreeHGlobal(lista);
        return erro == 0;
    }

    void Contar(IntPtr r)
    {
        if (Array.IndexOf(familia, Marshal.ReadInt32(r, 12)) < 0) return;
        int f = Marshal.ReadInt32(r, 24) == unchecked((int)0x802EC45A) ? 1 : 0;
        long quando = Marshal.ReadInt64(r, 16);
        lock (trava)
        {
            if (quantos[f]++ == 0) primeiro[f] = quando;
            ultimo[f] = quando;
        }
    }

    // Média desde a última leitura. -1 = o programa da frente não está entregando quadros como um jogo.
    public int Ler()
    {
        if (SemPermissao) return -1;
        if (sessao == 0) Iniciar();
        int pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        lock (trava)
        {
            if (pid != alvo) { alvo = pid; valor = -1; vazias = 0; familia = Familia(pid); }
            else
            {
                int f = quantos[0] > 1 ? 0 : 1;
                if (quantos[f] > 1 && ultimo[f] > primeiro[f]) { valor = (int)Math.Round((quantos[f] - 1) * 1e7 / (ultimo[f] - primeiro[f])); vazias = 0; }
                else if (++vazias > 2)
                {
                    valor = -1;
                    if (vazias % 4 == 3) familia = Familia(pid); // o jogo pode ter acabado de abrir ou trocado de processo
                }
            }
            quantos[0] = quantos[1] = 0;
        }
        return valor >= 10 ? valor : -1;      // janela comum só redesenha de vez em quando
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Processo
    {
        public int Tamanho, Uso, Id; public IntPtr Pilha; public int Modulo, Linhas, Pai, Prioridade, Marcas;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Nome;
    }
    [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(int o, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr h, ref Processo p);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr h, ref Processo p);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    // Jogos feitos com tecnologia de site são desenhados por processos do WebView2, filhos do jogo.
    static int[] Familia(int pid)
    {
        var todos = new List<int> { pid };
        IntPtr h = CreateToolhelp32Snapshot(2, 0);
        if (h == new IntPtr(-1)) return todos.ToArray();
        var web = new List<Processo>();
        var p = new Processo { Tamanho = Marshal.SizeOf(typeof(Processo)) };
        for (bool ha = Process32FirstW(h, ref p); ha; ha = Process32NextW(h, ref p))
            if (string.Equals(p.Nome, "msedgewebview2.exe", StringComparison.OrdinalIgnoreCase)) web.Add(p);
        CloseHandle(h);
        for (int i = 0; i < todos.Count; i++)
            foreach (var w in web) if (w.Pai == todos[i] && !todos.Contains(w.Id)) todos.Add(w.Id);
        return todos.ToArray();
    }

    void Encerrar()
    {
        IntPtr p = Propriedades();
        ControlTraceW(0, nome, p, 1);
        Marshal.FreeHGlobal(p);
    }

    public void Parar()
    {
        if (sessao == 0) return;
        Encerrar();
        sessao = 0; valor = -1;
    }
}
