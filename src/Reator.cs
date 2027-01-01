using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Reator")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

static class Programa
{
    [STAThread]
    static void Main(string[] args)
    {
#if FOTO
        Reator.Fotografar(args[0]);
#else
        bool primeiro;
        using (new Mutex(true, Reator.Titulo + ".MedidorDePC", out primeiro))
        {
            if (!primeiro) return;
            Application.EnableVisualStyles();
            Application.Run(new Reator());
        }
#endif
    }
}

class Reator : Form
{
#if TESTE
    public const string Titulo = "Reator teste"; // roda ao lado do programa de verdade
#else
    public const string Titulo = "Reator";
#endif

    // ---------- itens ----------
    const int CPU = 0, GPU = 1, MEM = 2, TECLADO = 3, MOUSE = 4, FONE = 5, FPS = 6, MIC = 7, Itens = 8;
    static readonly int[] Ordem = { FPS, CPU, GPU, MEM, TECLADO, MOUSE, FONE, MIC }; // na faixa e nos ajustes
    static readonly string[] Chaves = { "cpu", "gpu", "mem", "teclado", "mouse", "fone", "fps", "mic" };
    static readonly string[] Nomes = { "CPU", "GPU", "Memória", "Teclado", "Mouse", "Fone", "FPS do jogo", "Mudo do Discord" };
    static readonly string[] Curtos = { "CPU", "GPU", "MEM" };
    readonly bool[] ligado = { true, true, true, true, true, true, false, true };

    // ---------- medidas de desenho, em pixels a 100% ----------
    const float Alt = 26, LinhaAj = 24, LargAj = 194;
    const float LargMax = 800, AltMax = 400, Curva = 7, Seletor = 28;
    const float Vao = 12, Fim = 10;      // espaço entre um dado e outro, e depois do último

    // ---------- estado ----------
    readonly Medidor medidor = new Medidor();
    readonly Quadros quadrosAmd = new Quadros();
    readonly QuadrosWindows quadros = new QuadrosWindows(Titulo + " FPS");
    bool avisouFps;
    volatile int fps = -1;               // -1 = nenhum jogo sendo medido
    readonly Discord discord = new Discord();
    readonly Baterias leitorBaterias = new Baterias();
    volatile Bateria[] baterias = { new Bateria(), new Bateria(), new Bateria() };
    readonly double[] alvo = new double[3], valor = new double[3];
    readonly bool[] avisado = new bool[3];
    readonly float[] chave = new float[Itens + 2];
    float abre, impulso;                 // 0 = fechada, 1 = aberta; anda como uma mola e passa um pouco do ponto ao abrir
    bool fixo;                           // encaixada na borda de cima do monitor: sempre aberta e não arrasta
    int canto = -1;                      // onde ela encaixa: 0 esquerda, 1 centro, 2 direita (-1 = o mais perto)
    float preso, lado;                   // preso = 0 móvel, 1 encaixada; lado acompanha o canto
    float sobraE, sobraD;                // curvas que ligam a faixa à borda do monitor, fora da largura dela
    float dicas;                         // setinha e três pontinhos: só existem com o mouse em cima
    float ajuste, realce, larg, alt, alvoW, alvoH, mic, mudo, some;
    bool aberto, emAjustes, iniciaComWindows, semMovimento, perto;
    volatile bool telaCheia;             // jogo ou vídeo ocupando o monitor inteiro
    PointF centro;                       // centro do reator fechado, em pixels da tela
    float S = 1;
    int sobre = -1;                      // área sob o mouse
    readonly List<KeyValuePair<int, RectangleF>> areas = new List<KeyValuePair<int, RectangleF>>();
    const int SETA = 100, AJUSTES = 101, INICIAR = 102, SAIR = 103, CORPO = 104, ANIMAR = 105, MOVEL = 106, FIXO = 107, CANTO = 108; // CANTO + 0, 1 ou 2

    readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer();
    System.Threading.Timer leitor;
    readonly AutoResetEvent lerBaterias = new AutoResetEvent(true);
    NotifyIcon bandeja;
    int ultimoTick;
    double fase;

    // ---------- tela ----------
    Vidro vidro;
    Vidro.Placa placa;                   // o que está atrás, já desfocado; null = vidro liso
    IntPtr dc, dib, bits;
    Bitmap tela;
    Graphics g;
    Rectangle janela;

    static readonly Color Fundo = Color.Black, Tinta = Color.FromArgb(14, 16, 22);
    // Cada cor tem duas versões: a do vidro escuro e a do vidro claro.
    float claro;
    Color Dupla(int escura, int clara) { return Mistura(Color.FromArgb(escura), Color.FromArgb(clara), claro); }
    Color Texto { get { return Dupla(0xFFFFFF, 0x12141A); } }
    Color Rotulo { get { return Dupla(0xDEE1E8, 0x3A3E48); } }
    Color Apagado { get { return Dupla(0x98989F, 0x5F636E); } }
    Color Azul { get { return Dupla(0x64D2FF, 0x0068D6); } }
    Color Ambar { get { return Dupla(0xFFBA4F, 0x9A4F00); } }
    Color Vermelho { get { return Dupla(0xFF7971, 0xC4281E); } }
    Color Verde { get { return Dupla(0x4FDB77, 0x1A7F37); } }
    Color Base { get { return Mistura(Tinta, Color.FromArgb(250, 250, 252), claro); } }
    readonly Font fTexto = Fonte("Segoe UI Variable Text", "Segoe UI"), fValor = Fonte("Segoe UI Variable Text Semibold", "Segoe UI Semibold");
    static readonly StringFormat Tipo = new StringFormat(StringFormat.GenericTypographic);

    // A primeira só existe no Windows 11.
    static Font Fonte(string nome, string reserva)
    {
        var f = new Font(nome, 12, FontStyle.Regular, GraphicsUnit.Pixel);
        return f.Name == nome ? f : new Font(reserva, 12, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    public Reator() : this(true) { }

    Reator(bool vivo)
    {
        Text = Titulo;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        using (var gg = Graphics.FromHwnd(IntPtr.Zero)) S = vivo ? gg.DpiX / 96f : 1;
        var area = Screen.PrimaryScreen.WorkingArea;
        centro = new PointF(area.Right - 300 * S, area.Top + 13 * S);
        CriarTela();
        if (!vivo) return;

        // na primeira vez vale a preferência do Windows; depois, a chave "Animações"
        semMovimento = !SystemInformation.IsMenuAnimationEnabled && !SystemInformation.IsMinimizeRestoreAnimationEnabled;
        Carregar();
        abre = aberto ? 1 : 0;
        preso = fixo ? 1 : 0; lado = Math.Max(0, canto);
        for (int i = 0; i < chave.Length; i++) chave[i] = Marcado(i) ? 1 : 0;

        bandeja = new NotifyIcon { Text = "Reator", Icon = IconeBandeja(), Visible = true };
        bandeja.MouseClick += delegate { aberto = true; if (fixo) emAjustes = true; Salvar(); Acordar(); };

        ultimoTick = Environment.TickCount;
        relogio.Tick += delegate { Quadro(); };
        leitor = new System.Threading.Timer(delegate { Medir(); }, null, 0, Timeout.Infinite);
        var t = new Thread(CuidarDasBaterias) { IsBackground = true, Name = "baterias" };
        t.Start();
        new Thread(OuvirDiscord) { IsBackground = true, Name = "discord" }.Start();
        vidro = new Vidro(Handle, S);
        Quadro();
        relogio.Start();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x80 | 0x8 | 0x08000000; // camadas, fora do Alt+Tab, sempre por cima, não rouba o foco
            return p;
        }
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    // ---------- leituras em segundo plano ----------
    void Medir()
    {
        try
        {
            medidor.Ler(ligado[GPU]);
            alvo[0] = medidor.Cpu; alvo[1] = medidor.Gpu; alvo[2] = medidor.Mem;
            telaCheia = TelaCheia();
            fps = LerFps();
        }
        finally { leitor.Change(1500, Timeout.Infinite); }
    }

    // O driver da AMD conta sem pedir permissão, então vem primeiro. Nas outras placas, ou se ele
    // não enxerga o jogo (em janela, ou em notebook com duas placas), quem conta é o Windows.
    int seguidas;
    int LerFps()
    {
        if (!ligado[FPS]) { quadros.Parar(); return -1; }
        int n = quadrosAmd.Ler();
        if (n < 0) n = quadros.Ler();
        // em janela, espera três leituras seguidas: um programa comum só redesenha por instantes
        seguidas = n < 0 ? 0 : Math.Min(3, seguidas + 1);
        return telaCheia || seguidas == 3 ? n : -1;
    }

    void CuidarDasBaterias()
    {
        for (; ; )
        {
            if (lerBaterias.WaitOne(5 * 60 * 1000)) leitorBaterias.Recomecar(); // algo mudou: pergunta a todos de novo
            Thread.Sleep(1500);          // junta vários avisos seguidos de USB em uma leitura só
            lerBaterias.Reset();
            if (ligado[TECLADO] || ligado[MOUSE] || ligado[FONE])
                baterias = leitorBaterias.Ler(new[] { ligado[TECLADO], ligado[MOUSE], ligado[FONE] });
        }
    }

    void OuvirDiscord()
    {
        for (; ; )
        {
            if (ligado[MIC]) Thread.Sleep(discord.Ler());
            else { discord.Parar(); Thread.Sleep(1000); }
        }
    }

    protected override void WndProc(ref Message m)
    {
#if TESTE
        if (m.Msg == 0x8001) { Rato = new Point(m.WParam.ToInt32(), m.LParam.ToInt32()); Acordar(); }
#endif
        if (m.Msg == 0x219) lerBaterias.Set(); // aparelho conectado ou removido
        base.WndProc(ref m);
    }

    void AvisarFpsSemPermissao()
    {
        if (avisouFps || !ligado[FPS] || !quadros.SemPermissao) return;
        avisouFps = true;
        bandeja.ShowBalloonTip(8000, quadrosAmd.Disponivel ? "FPS de jogo em janela precisa de permissão" : "FPS precisa de permissão", "Feche o Reator e abra com o botão direito, em \"Executar como administrador\".", ToolTipIcon.None);
    }

    void AvisarBateriaBaixa()
    {
        for (int i = 0; i < 3; i++)
        {
            var b = baterias[i];
            if (!ligado[TECLADO + i] || b.Nivel < 0 || !b.Presente) continue;
            if (b.Carregando || b.Nivel > 25) avisado[i] = false;
            else if (b.Nivel <= 20 && !avisado[i])
            {
                avisado[i] = true;
                bandeja.ShowBalloonTip(6000, Nomes[TECLADO + i] + " com " + b.Nivel + "% de bateria", "Hora de carregar.", ToolTipIcon.None);
            }
        }
    }

    // ---------- animação ----------
    void Acordar() { relogio.Interval = 15; }

    void Quadro()
    {
        int agora = Environment.TickCount;
        float dt = Math.Min(0.1f, (agora - ultimoTick) / 1000f);
        ultimoTick = agora;

        // confere a cada quadro, e não só a cada medição: com um jogo na frente, o vidro para de ler a tela na hora
        telaCheia = TelaCheia();
        Olhar();
        float destino = aberto ? 1 : 0;
        bool abrindo = abre != destino;
        if (abrindo) Mola(destino, dt);
        bool mexe = abrindo | Ir(ref ajuste, emAjustes && aberto ? 1 : 0, dt, 13) | Ir(ref realce, sobre >= 0 ? 1 : 0, dt, 16)
            | Ir(ref mic, ligado[MIC] && discord.Estado >= 0 ? 1 : 0, dt, 14) | Ir(ref mudo, discord.Estado == 1 ? 1 : 0, dt, 18)
            | Ir(ref some, atravessa ? 1 : 0, dt, 16)
            | Ir(ref dicas, perto ? 1 : 0, dt, 14) | Ir(ref preso, fixo ? 1 : 0, dt, 11) | Ir(ref lado, Math.Max(0, canto), dt, 11)
            | Ir(ref larg, alvoW, dt, abrindo ? 45 : 14) | Ir(ref alt, alvoH, dt, 14);
        for (int i = 0; i < chave.Length; i++) mexe |= Ir(ref chave[i], Marcado(i) ? 1 : 0, dt, 16);
        bool parado = semMovimento, mudou = mexe || arrastando;
        for (int i = 0; i < 3; i++)
        {
            double d = alvo[i] - valor[i];
            if (d == 0) continue;
            valor[i] = Math.Abs(d) < 0.003 ? alvo[i] : valor[i] + d * (1 - Math.Exp(-dt * 7));
            mudou = true;
        }
        // a luz gira mais rápido quanto maior a carga
        if (!parado) fase = (fase + dt * (1.1 + 2.6 * Carga())) % (2 * Math.PI);

        AvisarBateriaBaixa();
        AvisarFpsSemPermissao();
        // sem animação, a faixa só é refeita quando algo muda
        var nova = vidro.Pegar();
        if (nova != null || telaCheia || vidro.Falhou)
        {
            if (placa != null) { placa.Dispose(); mudou = true; }
            placa = telaCheia || vidro.Falhou ? null : nova;
            if (placa != nova && nova != null) nova.Dispose();
            mudou |= placa != null;
        }
        if (!parado || mudou || sobre != sobreAntes || fps != fpsAntes || baterias != bateriasAntes || agora - ultimoDesenho > 5000 || agora < ultimoDesenho)
        {
            Desenhar();
            Mostrar();
            sobreAntes = sobre; fpsAntes = fps; bateriasAntes = baterias; ultimoDesenho = agora;
        }
        vidro.Pedir(telaCheia ? Rectangle.Empty : janela);
        int ritmo = mexe || arrastando ? 15 : atravessa || vidro.Mexendo && !telaCheia ? 33 : parado ? 250 : telaCheia ? 66 : 33; // em jogo, metade dos quadros
        if (relogio.Interval != ritmo) relogio.Interval = ritmo;
    }

    int sobreAntes = -1, fpsAntes = -1, ultimoDesenho;
    Bateria[] bateriasAntes;

    bool Ir(ref float x, float a, float dt, float vel)
    {
        if (x == a) return false;
        x += (a - x) * (1 - (float)Math.Exp(-dt * vel));
        if (semMovimento || Math.Abs(a - x) < (a > 2 ? 0.25f : 0.003f)) x = a;
        return true;
    }

    // Ao fechar, freia sem passar do ponto: a faixa não pode ficar menor que o anel.
    void Mola(float destino, float dt)
    {
        const float Forca = 95;
        float freio = destino > 0 ? 14 : 20;
        for (float t = dt; t > 0; t -= 0.005f)
        {
            float d = Math.Min(t, 0.005f);
            impulso += ((destino - abre) * Forca - impulso * freio) * d;
            abre = Math.Max(0, abre + impulso * d);
        }
        if (semMovimento || Math.Abs(destino - abre) < 0.002f && Math.Abs(impulso) < 0.03f) { abre = destino; impulso = 0; }
    }

    // ---------- geometria ----------
    struct Trecho { public string Nome, Valor; public Color Cor; public float X, W; }

    List<int> LinhasDeBateria()
    {
        var l = new List<int>();
        for (int i = 0; i < 3; i++) if (ligado[TECLADO + i] && baterias[i].Presente && baterias[i].Nivel >= 0) l.Add(TECLADO + i);
        return l;
    }

    // O fone só ganha lugar nos ajustes de quem tem um que informa a bateria.
    bool Existe(int i) { return i != FONE || baterias[2].Nivel >= 0; }
    int LinhasDeAjuste() { return Itens + 3 - (Existe(FONE) ? 0 : 1); }

    // Monta a linha: "CPU 21%  GPU 0%  MEM 61%  Teclado 98%". Devolve onde ela termina.
    float Montar(List<Trecho> l)
    {
        var bs = baterias;
        float x = Inicio();
        int f = fps;
        // fixa, guarda o lugar do FPS mesmo sem jogo, para nada sair do lugar
        if (ligado[FPS] && (f >= 0 || fixo)) x = Juntar(l, x, "FPS", f >= 0 ? f.ToString() : "--", f >= 0 ? Texto : Rotulo, fixo ? "000" : "00%");
        for (int i = 0; i < 3; i++)
            if (ligado[i]) x = Juntar(l, x, Curtos[i], Pct(valor[i]), Calor(i) >= 1 ? Cor(Calor(i)) : Texto);
        foreach (int item in LinhasDeBateria())
        {
            var b = bs[item - TECLADO];
            Color c = (DateTime.Now - b.Quando).TotalMinutes > 12 ? Rotulo
                    : b.Carregando ? Verde : b.Nivel <= 20 ? Vermelho : b.Nivel <= 35 ? Ambar : Texto;
            x = Juntar(l, x, Nomes[item], b.Nivel + "%", c);
        }
        return l.Count > 0 ? x - Vao + Fim : x;
    }

    float Inicio() { return Alt + 3 + 18 * mic; }

    float Juntar(List<Trecho> l, float x, string nome, string val, Color cor, string minimo = "00%")
    {
        float n = Medida(nome, fTexto) + 4;
        // largura mínima de dois dígitos, para a faixa não tremer a cada leitura
        float w = n + Math.Max(Medida(val, fValor), Medida(minimo, fValor));
        l.Add(new Trecho { Nome = nome, Valor = val, Cor = cor, X = x, W = n });
        return x + w + Vao;
    }

    float LarguraAlvo(float fimDaLinha)
    {
        if (emAjustes && aberto) return LargAj;
        string n = NumeroDentro();
        int d = perto && !fixo ? 1 : 0;
        float fechada = Inicio() - 1 + (n == null ? 0 : Medida(n, fValor) + 9) + 14 * d;
        return Mix(fechada, fimDaLinha - 1 + 30 * d, abre);
    }

    float AlturaAlvo() { return emAjustes && aberto ? Alt + LinhasDeAjuste() * LinhaAj + Seletor * (fixo ? 2 : 1) + 17 : Alt; }

    static float Mix(float a, float b, float t) { return a + (b - a) * t; }

    // ---------- desenho ----------
    void Desenhar()
    {
        claro = placa != null ? placa.Claro : 0;
        var linha = new List<Trecho>();
        float fim = Montar(linha);
        alvoW = LarguraAlvo(fim); alvoH = AlturaAlvo();
        if (larg == 0) { larg = alvoW; alt = alvoH; }

        var a = Screen.FromPoint(Point.Round(centro)).WorkingArea;
        float w = (float)Math.Round(larg * S) / S, h = alt; // largura em pixels inteiros: encosta certinho na borda
        // solta, fica onde foi deixada; encaixada, encosta no alto; no meio do caminho, desliza
        float x = Mix(Math.Max(a.Left, Math.Min(centro.X - Alt / 2 * S, a.Right - w * S)), a.Left + (a.Width - w * S) * lado / 2, preso);
        float y = Mix(Math.Max(a.Top, Math.Min(centro.Y - Alt / 2 * S, a.Bottom - h * S)), a.Top, preso);
        sobraE = (float)Math.Round(Curva * preso * Math.Min(1, lado) * S) / S;
        sobraD = (float)Math.Round(Curva * preso * Math.Min(1, 2 - lado) * S) / S;
        janela = new Rectangle((int)Math.Round(x - sobraE * S), (int)Math.Round(y), (int)Math.Ceiling((sobraE + w + sobraD) * S - 0.01f), (int)Math.Ceiling(h * S));

        g.ResetTransform();
        g.ResetClip();
        g.SetClip(new Rectangle(0, 0, janela.Width, janela.Height));
        g.TextRenderingHint = placa != null ? TextRenderingHint.ClearTypeGridFit : TextRenderingHint.AntiAliasGridFit; // o ClearType só funciona sobre fundo opaco
        g.Clear(Color.Transparent);
        g.ScaleTransform(S, S);
        g.TranslateTransform(sobraE, 0);
        areas.Clear();
        Area(CORPO, 0, 0, w, h);

        DesenharVidro(w, h);

        Color cor = CorDaCarga();
        float meio = Alt / 2;
        bool noInicio = fixo && lado > 1;    // no canto direito, os pontinhos ficam longe do X das janelas
        float texto = abre * (1 - ajuste);
        DesenharNucleo(cor, noInicio && texto > 0.5f ? 1 - texto * dicas : 1); // e tomam o lugar do anel
        Alerta(meio, meio);

        // o texto só existe até a setinha: a faixa se abre como uma cortina
        var corte = g.Save();
        g.SetClip(new RectangleF(0, 0, w - 8 - (noInicio ? 0 : Mix(Mix(12, 21, abre), 27, preso)) * dicas, h), CombineMode.Intersect);
        if (texto > 0.01f)
            foreach (var t in linha)
            {
                EscreverNoVidro(t.Nome, fTexto, Rotulo, texto, t.X, meio);
                EscreverNoVidro(t.Valor, fValor, t.Cor, texto, t.X + t.W, meio);
            }
        string so = NumeroDentro();
        if (so != null && abre < 1) EscreverNoVidro(so, fValor, Texto, 1 - abre, Inicio(), meio);
        g.Restore(corte);

        if (texto > 0.5f && dicas > 0.01f)
        {
            float onde = noInicio ? 9 : w - 28 + 9 * preso;
            using (var b = new SolidBrush(Alfa(Base, texto * dicas * 0.45f)))
            using (var c = Caixa(onde - 5, meio - 5, 18, 10, 5)) g.FillPath(b, c);
            using (var b = new SolidBrush(Alfa(sobre == AJUSTES ? Texto : Rotulo, texto * dicas)))
                for (int i = 0; i < 3; i++) Disco(b, onde + i * 4, meio, 1.1f);
            if (noInicio) Area(AJUSTES, 0, 0, Alt, Alt);
            else Area(AJUSTES, w - 33 + 9 * preso, 0, fixo ? 24 : 17, Alt);
        }
        if (ajuste > 0.01f) DesenharAjustes(ajuste, w);
        float seta = fixo ? ajuste : Math.Max(ajuste, dicas); // encaixada, a setinha só serve para sair dos ajustes
        if (seta > 0.01f) DesenharSeta(w - 9 - 3 * ajuste, meio, seta);
    }

    // Vidro fosco que acompanha o fundo, com um fio de luz na borda. Nos ajustes fica mais fechado, porque ali há mais o que ler.
    void DesenharVidro(float w, float h)
    {
        float r = Mix(Alt / 2, 16, ajuste);
        using (var c = Contorno(w, h, r))
        {
            if (placa != null)
                using (var b = new TextureBrush(placa.Imagem, WrapMode.TileFlipXY)) // espelha se a faixa crescer antes da próxima leitura
                {
                    b.ScaleTransform(1 / S, 1 / S);
                    b.TranslateTransform(placa.Onde.X - janela.X - sobraE * S, placa.Onde.Y - janela.Y);
                    g.FillPath(b, c);
                }
            using (var b = new SolidBrush(Alfa(Base, placa != null ? 0.6f * ajuste : Mix(0.55f, 0.88f, ajuste)))) g.FillPath(b, c);
        }
        var estado = g.Save();
        g.TranslateTransform(0.5f, 0.5f);
        using (var c = Contorno(w - 1, h - 1, r - 0.5f))
        using (var b = new LinearGradientBrush(new RectangleF(0, -1, 1, h + 2), Alfa(Color.White, 0.6f * (1 - preso)), Alfa(Color.White, 0.4f), 90f))
        {
            using (var pen = new Pen(b, 1)) g.DrawPath(pen, c);
            if (claro > 0) using (var pen = new Pen(Alfa(Color.Black, 0.2f * claro), 1)) g.DrawPath(pen, c); // senão a borda some em página branca
        }
        g.Restore(estado);
    }

    // O reator é desenhado quatro vezes maior e reduzido com filtro bom: sai liso mesmo com 20 px.
    const int Lado = 26, Comprido = 46, Fino = 4;
    Bitmap grande;

    void DesenharNucleo(Color cor, float a)
    {
        int px = (int)Math.Round(Lado * S), py = px, larguraPx = (int)Math.Round(Comprido * S);
        if (grande == null) grande = new Bitmap(larguraPx * Fino, py * Fino, PixelFormat.Format32bppPArgb);
        Graphics fora = g;
        using (g = Graphics.FromImage(grande))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            g.ScaleTransform(px * Fino / 26f, px * Fino / 26f);
            if (placa == null) using (var b = new SolidBrush(Alfa(Base, 0.42f))) Disco(b, 13, 13, 10.6f); // sem o fosco, um apoio escuro
            Nucleo(13, 13, cor);
            if (mic > 0.01f) Microfone(33, 13);
        }
        g = fora;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float corte = a < 1 ? 26 : 0; // só o anel some; o microfone fica
        if (a < 1) Imagem(grande, new RectangleF(0, 0, 26, 26), new Rectangle(0, 0, px * Fino, py * Fino), a);
        Imagem(grande, new RectangleF(corte, 0, larguraPx / S - corte, py / S), new Rectangle((int)(corte / 26 * px * Fino), 0, grande.Width - (int)(corte / 26 * px * Fino), grande.Height), 1);
    }

    void Imagem(Bitmap b, RectangleF onde, Rectangle parte, float a)
    {
        if (a < 0.01f) return;
        if (a > 0.99f) { g.DrawImage(b, onde, parte, GraphicsUnit.Pixel); return; }
        using (var at = new ImageAttributes())
        {
            at.SetColorMatrix(new ColorMatrix { Matrix33 = a });
            g.DrawImage(b, new[] { onde.Location, new PointF(onde.Right, onde.Top), new PointF(onde.Left, onde.Bottom) }, parte, GraphicsUnit.Pixel, at);
        }
    }

    // Branco = aberto. Vermelho e riscado = mudo.
    void Microfone(float x, float y)
    {
        if (placa == null) using (var b = new SolidBrush(Alfa(Base, 0.42f * mic))) Disco(b, x, y, 9);
        Color c = Alfa(Mistura(Texto, Vermelho, mudo), mic);
        using (var corpo = Caixa(x - 2.3f, y - 6.5f, 4.6f, 8, 2.3f))
        using (var b = new SolidBrush(c)) g.FillPath(b, corpo);
        using (var pen = new Pen(c, 1.25f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawArc(pen, x - 4.3f, y - 5, 8.6f, 8.6f, 10, 160);
            g.DrawLine(pen, x, y + 3.8f, x, y + 5.8f);
            g.DrawLine(pen, x - 2, y + 5.8f, x + 2, y + 5.8f);
        }
        if (mudo < 0.01f) return;
        PointF de = new PointF(x - 5.2f, y - 5.6f), ate = new PointF(Mix(x - 5.2f, x + 5.2f, mudo), Mix(y - 5.6f, y + 5.2f, mudo));
        // recorta em volta do risco, em vez de pintar de preto
        g.CompositingMode = CompositingMode.SourceCopy;
        using (var pen = new Pen(Alfa(Base, placa == null ? 0.42f * mic : 0), 3.4f)) g.DrawLine(pen, de, ate);
        g.CompositingMode = CompositingMode.SourceOver;
        using (var pen = new Pen(c, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, de, ate);
    }

    // Um anel que enche com a carga, uma luz que dá a volta por dentro e um centro que respira.
    void Nucleo(float x, float y, Color cor)
    {
        const float R = 8;
        float carga = (float)Math.Min(1, Carga()), sopro = 0.5f + 0.5f * (float)Math.Sin(2 * fase);
        using (var pen = new Pen(Alfa(cor, 0.26f), 2.2f)) Aro(pen, x, y, R);
        using (var pen = new Pen(cor, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(pen, x - R, y - R, 2 * R, 2 * R, -90, Math.Max(1, 360 * carga));
        using (var b = new SolidBrush(Alfa(cor, 0.9f)))
            Disco(b, x + 4.9f * (float)Math.Cos(fase), y + 4.9f * (float)Math.Sin(fase), 1.05f);
        using (var b = new SolidBrush(Alfa(Texto, 0.6f + 0.4f * sopro))) Disco(b, x, y, 2.2f + 0.5f * sopro);
    }

    void DesenharAjustes(float a, float w)
    {
        Escrever("Mostrar", fTexto, Alfa(Apagado, a), Inicio(), Alt / 2);
        var corte = g.Save();
        g.SetClip(new RectangleF(0, Alt, w, Math.Max(0, alt - Alt - 2)), CombineMode.Intersect);
        float y = Alt + 2;
        for (int k = 0; k < Itens + 3; k++)
        {
            int i = k < Itens ? Ordem[k] : k;
            if (!Existe(i)) continue;
            if (i == Itens)
            {
                using (var pen = new Pen(Alfa(Apagado, a * 0.25f))) g.DrawLine(pen, 13, y + 4, w - 13, y + 4);
                y += 8;
                DesenharSeletor(y + 2, w, a, new[] { "Móvel", "Fixo" }, preso, fixo ? 1 : 0, MOVEL);
                y += Seletor;
                if (preso > 0.01f) DesenharSeletor(y + 2, w, a * preso, new[] { "Esquerda", "Centro", "Direita" }, lado, canto, CANTO);
                y += Seletor * preso;
            }
            int id = i < Itens ? i : i == Itens ? ANIMAR : i == Itens + 1 ? INICIAR : SAIR;
            if (sobre == id && emAjustes)
                using (var c = Caixa(5, y, w - 10, LinhaAj, 8))
                using (var b = new SolidBrush(Alfa(Texto, a * 0.07f * realce))) g.FillPath(b, c);
            float m = y + LinhaAj / 2;
            Escrever(i < Itens ? Nomes[i] : i == Itens ? "Animações" : i == Itens + 1 ? "Abrir com o Windows" : "Fechar o Reator", fTexto, Alfa(Texto, a), 13, m);
            if (i < chave.Length) Interruptor(w - 39, m, chave[i], a);
            if (emAjustes) Area(id, 4, y, w - 8, LinhaAj);
            y += LinhaAj;
        }
        g.Restore(corte);
    }

    // Botões lado a lado; a marca desliza até o escolhido.
    void DesenharSeletor(float y, float w, float a, string[] nomes, float marca, int escolhido, int id)
    {
        float parte = (w - 26) / nomes.Length, m = y + 11;
        using (var c = Caixa(13, y, w - 26, 22, 7))
        using (var b = new SolidBrush(Alfa(Texto, a * 0.10f))) g.FillPath(b, c);
        using (var c = Caixa(15 + parte * marca, y + 2, parte - 4, 18, 5.5f))
        using (var b = new SolidBrush(Alfa(Dupla(0x636366, 0xFFFFFF), a))) g.FillPath(b, c);
        for (int i = 0; i < nomes.Length; i++)
        {
            float x = 13 + parte * i;
            Escrever(nomes[i], fTexto, Alfa(escolhido == i || sobre == id + i ? Texto : Apagado, a), x + (parte - Medida(nomes[i], fTexto)) / 2, m);
            if (emAjustes) Area(id + i, x, y, parte, 22);
        }
    }

    // Solta é uma cápsula. Encaixada, o alto fica reto e se abre em curva para os lados, como se a faixa saísse do monitor.
    GraphicsPath Contorno(float w, float h, float r)
    {
        float alto = r * (1 - preso), e = r * Mix(1, Math.Min(1, lado), preso), d = r * Mix(1, Math.Min(1, 2 - lado), preso);
        var p = new GraphicsPath();
        if (sobraE > 0.1f) p.AddArc(-2 * sobraE, 0, 2 * sobraE, 2 * sobraE, 270, 90);
        // o contorno desce pela esquerda, passa por baixo e sobe pela direita
        else if (alto > 0.1f) p.AddArc(0, 0, 2 * alto, 2 * alto, 270, -90);
        else p.AddLine(0, 0, 0, 1);
        if (e > 0.1f) p.AddArc(0, h - 2 * e, 2 * e, 2 * e, 180, -90); else p.AddLine(0, h, 1, h);
        if (d > 0.1f) p.AddArc(w - 2 * d, h - 2 * d, 2 * d, 2 * d, 90, -90); else p.AddLine(w - 1, h, w, h);
        if (sobraD > 0.1f) p.AddArc(w, 0, 2 * sobraD, 2 * sobraD, 180, 90);
        else if (alto > 0.1f) p.AddArc(w - 2 * alto, 0, 2 * alto, 2 * alto, 0, -90);
        else p.AddLine(w, 1, w, 0);
        p.CloseFigure();
        return p;
    }

    // Aponta para fora quando recolhida, para dentro quando aberta e para cima nos ajustes.
    void DesenharSeta(float x, float y, float a)
    {
        double ang = Math.PI * (abre + 0.5 * ajuste);
        float cs = (float)Math.Cos(ang), sn = (float)Math.Sin(ang);
        Func<float, float, PointF> gira = delegate(float px, float py) { return new PointF(x + px * cs - py * sn, y + px * sn + py * cs); };
        using (var pen = new Pen(Alfa(sobre == SETA ? Texto : Rotulo, a), 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(pen, new[] { gira(-1.4f, -2.8f), gira(1.4f, 0), gira(-1.4f, 2.8f) });
        if (!fixo || emAjustes) Area(SETA, x - 7, 0, 19, Alt);
    }

    // Ponto âmbar no reator recolhido quando algum aparelho está com pouca bateria.
    void Alerta(float cx, float cy)
    {
        if (abre > 0.5f) return;
        foreach (int i in LinhasDeBateria())
        {
            var b = baterias[i - TECLADO];
            if (!b.Presente || b.Nivel < 0 || b.Nivel > 20 || b.Carregando) continue;
            using (var f = new SolidBrush(Alfa(Base, 0.7f * (1 - abre * 2)))) Disco(f, cx + 6.5f, cy - 6.5f, 3.6f);
            using (var f = new SolidBrush(Alfa(Ambar, 1 - abre * 2))) Disco(f, cx + 6.5f, cy - 6.5f, 2.4f);
            return;
        }
    }

    // ---------- peças ----------
    void Interruptor(float x, float y, float t, float a)
    {
        using (var c = Caixa(x, y - 7.5f, 26, 15, 7.5f))
        using (var b = new SolidBrush(Alfa(Mistura(Dupla(0x4A4A50, 0xB4B7C0), Dupla(0x30D158, 0x2DA44E), t), a))) g.FillPath(b, c);
        using (var b = new SolidBrush(Alfa(Color.White, a))) Disco(b, x + 7.5f + 11 * t, y, 6.1f);
    }

    void Disco(Brush b, float x, float y, float r) { g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r); }
    void Aro(Pen p, float x, float y, float r) { g.DrawEllipse(p, x - r, y - r, 2 * r, 2 * r); }
    // Encaixa o texto no pixel inteiro; fora dele as letras borram.
    void Escrever(string s, Font f, Color c, float x, float y)
    {
        if (placa == null) { EscreverNitido(s, f, c, (float)Math.Round(x * S), (float)Math.Round((y - f.GetHeight(96) / 2) * S)); return; }
        using (var b = new SolidBrush(c))
            g.DrawString(s, f, b, (float)Math.Round(x * S) / S, (float)Math.Round((y - f.GetHeight(96) / 2) * S) / S, Tipo);
    }

    // Sombra macia só em volta das letras: o vidro continua claro e o número se lê até sobre uma página branca.
    // Cada palavra é borrada uma vez e guardada.
    readonly Dictionary<string, Bitmap> sombras = new Dictionary<string, Bitmap>();
    int Margem { get { return (int)Math.Ceiling(5 * S); } }

    void EscreverNoVidro(string s, Font f, Color c, float a, float x, float y)
    {
        string chaveSombra = (f == fValor ? "v" : "t") + s;
        Bitmap b;
        if (!sombras.TryGetValue(chaveSombra, out b)) sombras[chaveSombra] = b = Sombra(s, f);
        float px = (float)Math.Round(x * S) - Margem, py = (float)Math.Round((y - f.GetHeight(96) / 2) * S) - Margem;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        // no vidro claro a letra é escura e não precisa de sombra
        Imagem(b, new RectangleF(px / S, py / S, b.Width / S, b.Height / S), new Rectangle(0, 0, b.Width, b.Height), a * (1 - claro) * (placa == null ? 1 : 0.5f));
        Escrever(s, f, Alfa(c, a), x, y);
    }

    // O Windows só faz a letra nítida (ClearType) sobre fundo opaco. No vidro transparente, ela é desenhada à parte
    // e cada subpixel vira cor e transparência: fica com a mesma nitidez.
    readonly Dictionary<string, Bitmap> letras = new Dictionary<string, Bitmap>();

    void EscreverNitido(string s, Font f, Color c, float px, float py)
    {
        string nome = (f == fValor ? "v" : "t") + (c.ToArgb() & 0xFFFFFF) + ":" + s;
        Bitmap b;
        if (!letras.TryGetValue(nome, out b))
        {
            if (letras.Count > 300) { foreach (var v in letras.Values) v.Dispose(); letras.Clear(); }
            letras[nome] = b = Letra(s, f, c);
        }
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        Imagem(b, new RectangleF((px - 2) / S, py / S, b.Width / S, b.Height / S), new Rectangle(0, 0, b.Width, b.Height), c.A / 255f);
    }

    Bitmap Letra(string s, Font f, Color c)
    {
        int w = (int)Math.Ceiling(Medida(s, f) * S) + 6, h = (int)Math.Ceiling(f.GetHeight(96) * S) + 2;
        var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var gg = Graphics.FromImage(b))
        {
            gg.Clear(Color.Black);
            gg.PixelOffsetMode = PixelOffsetMode.HighQuality;
            gg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            gg.ScaleTransform(S, S);
            gg.DrawString(s, f, Brushes.White, 2 / S, 0, Tipo);
        }
        var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        var p = new int[w * h];
        Marshal.Copy(d.Scan0, p, 0, p.Length);
        for (int i = 0; i < p.Length; i++)
        {
            int r = p[i] >> 16 & 255, v = p[i] >> 8 & 255, z = p[i] & 255, a = Math.Max(r, Math.Max(v, z));
            p[i] = a << 24 | (c.R * r + Tinta.R * (a - r)) / 255 << 16 | (c.G * v + Tinta.G * (a - v)) / 255 << 8 | (c.B * z + Tinta.B * (a - z)) / 255;
        }
        Marshal.Copy(p, 0, d.Scan0, p.Length);
        b.UnlockBits(d);
        return b;
    }

    Bitmap Sombra(string s, Font f)
    {
        int m = Margem, w = (int)Math.Ceiling(Medida(s, f) * S) + 2 * m, h = (int)Math.Ceiling(f.GetHeight(96) * S) + 2 * m;
        var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var gg = Graphics.FromImage(b))
        {
            gg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            gg.ScaleTransform(S, S);
            gg.DrawString(s, f, Brushes.Black, m / S, m / S, Tipo);
        }
        var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        var p = new int[w * h];
        Marshal.Copy(d.Scan0, p, 0, p.Length);
        for (int i = 0; i < p.Length; i++) p[i] = (int)((uint)p[i] >> 24);
        int raio = Math.Max(1, (int)Math.Round(S));
        for (int vez = 0; vez < 2; vez++) p = Borrar(Borrar(p, w, h, raio, 1, 0), w, h, raio, 0, 1);
        for (int i = 0; i < p.Length; i++) p[i] = (int)((uint)Math.Min(165, p[i] * 2) << 24);
        Marshal.Copy(p, 0, d.Scan0, p.Length);
        b.UnlockBits(d);
        return b;
    }

    static int[] Borrar(int[] p, int w, int h, int raio, int dx, int dy)
    {
        var r = new int[p.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int soma = 0;
                for (int k = -raio; k <= raio; k++)
                {
                    int i = x + k * dx, j = y + k * dy;
                    if (i >= 0 && i < w && j >= 0 && j < h) soma += p[j * w + i];
                }
                r[y * w + x] = soma / (2 * raio + 1);
            }
        return r;
    }

    float Medida(string s, Font f) { return g.MeasureString(s, f, PointF.Empty, Tipo).Width; }

    static GraphicsPath Caixa(float x, float y, float w, float h, float r)
    {
        r = Math.Max(0.5f, Math.Min(r, Math.Min(w, h) / 2));
        float d = 2 * r; var p = new GraphicsPath();
        p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    static Color Alfa(Color c, float a) { return Color.FromArgb((int)(255 * Math.Max(0, Math.Min(1, a))), c); }
    static Color Mistura(Color a, Color b, float t) { return Color.FromArgb((int)Mix(a.R, b.R, t), (int)Mix(a.G, b.G, t), (int)Mix(a.B, b.B, t)); }
    static readonly CultureInfo Br = new CultureInfo("pt-BR");
    static string Pct(double v) { return (int)Math.Round(v * 100) + "%"; }

    // ---------- carga e cor ----------
    // O anel segue o mais ocupado entre CPU e GPU; a memória só conta se for a única medida ligada.
    double Carga()
    {
        double c = 0;
        if (ligado[CPU]) c = valor[CPU];
        if (ligado[GPU]) c = Math.Max(c, valor[GPU]);
        return ligado[CPU] || ligado[GPU] ? c : ligado[MEM] ? valor[MEM] : 0;
    }

    // 0 = azul, 1 = âmbar, 2 = vermelho. Memória cheia é normal, então esquenta mais tarde.
    double Calor(int i)
    {
        double meio = i == MEM ? 0.86 : 0.78, fim = i == MEM ? 0.96 : 0.95, inicio = meio - 0.08, v = valor[i];
        return v <= inicio ? 0 : v <= meio ? (v - inicio) / (meio - inicio) : 1 + Math.Min(1, (v - meio) / (fim - meio));
    }

    Color Cor(double calor) { return calor <= 1 ? Mistura(Azul, Ambar, (float)calor) : Mistura(Ambar, Vermelho, (float)calor - 1); }

    Color CorDaCarga()
    {
        double c = 0;
        for (int i = 0; i < 3; i++) if (ligado[i]) c = Math.Max(c, Calor(i));
        return Cor(c);
    }

    // Só um item ligado: o número dele fica ao lado do reator mesmo recolhido.
    string NumeroDentro()
    {
        int unico = -1;
        for (int i = 0; i < MIC; i++) if (ligado[i] && Existe(i)) { if (unico >= 0) return null; unico = i; }
        if (unico < 0) return null;
        if (unico == FPS) return fps >= 0 ? fps.ToString() : "--";
        if (unico < 3) return Pct(valor[unico]);
        var b = baterias[unico - TECLADO];
        return b.Presente && b.Nivel >= 0 ? b.Nivel + "%" : "--";
    }

    // ---------- mouse ----------
    bool apertado, arrastando;
    Point inicioMouse;
    PointF inicioCentro;

    void Area(int id, float x, float y, float w, float h) { areas.Add(new KeyValuePair<int, RectangleF>(id, new RectangleF(x, y, w, h))); }

    int Achar(Point p)
    {
        float x = p.X / S - sobraE, y = p.Y / S; int achou = -1;
        foreach (var a in areas) if (a.Value.Contains(x, y) && (achou < 0 || achou == CORPO)) achou = a.Key;
        return achou;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        apertado = true; arrastando = false;
        inicioMouse = Rato;
        // arrasta a partir de onde a faixa está de fato, já que a borda da tela pode tê-la empurrado
        inicioCentro = new PointF(janela.X + Alt / 2 * S, janela.Y + Alt / 2 * S);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (apertado)
        {
            Point m = Rato; int dx = m.X - inicioMouse.X, dy = m.Y - inicioMouse.Y;
            if (!arrastando && !fixo && preso == 0 && dx * dx + dy * dy > 25) { arrastando = true; Acordar(); }
            if (arrastando) centro = Prender(new PointF(inicioCentro.X + dx, inicioCentro.Y + dy));
            return;
        }
        Olhar();
    }

    // Com o mouse em cima, a faixa fica quase transparente e o clique vai para o que está atrás dela.
    // Só a setinha e os três pontinhos, que aparecem nessa hora, continuam visíveis e clicáveis. Nos ajustes, o painel todo funciona normalmente.
    bool atravessa, clicou;
    Point ondeClicou;

    void Olhar()
    {
        if (apertado) return;
        Point m = Rato;
        int id = Achar(new Point(m.X - janela.X, m.Y - janela.Y));
        if (perto != (id >= 0)) { perto = id >= 0; Acordar(); }
        // depois de um clique, continua visível até o mouse andar um pouco: dá tempo de ler o que abriu
        if (id < 0 || Math.Abs(m.X - ondeClicou.X) + Math.Abs(m.Y - ondeClicou.Y) > 12 * S) clicou = false;
        bool passa = id == CORPO && !clicou && !emAjustes && ajuste < 0.01f && abre == (aberto ? 1 : 0);
        if (passa != atravessa)
        {
            atravessa = passa;
            int estilo = GetWindowLong(Handle, -20);
            SetWindowLong(Handle, -20, passa ? estilo | 0x20 : estilo & ~0x20); // 0x20 = o mouse não enxerga a janela
            Acordar();
        }
        if (id == CORPO) id = -1;
        if (id != sobre) { sobre = id; Cursor = id >= 0 ? Cursors.Hand : Cursors.Default; Acordar(); }
    }

#if TESTE
    Point Rato = new Point(-999, -999);  // o teste informa a posição, sem mexer no mouse de verdade
#else
    static Point Rato { get { return Cursor.Position; } }
#endif

    protected override void OnMouseLeave(EventArgs e) { if (sobre >= 0) { sobre = -1; Acordar(); } }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) { aberto = emAjustes = true; Acordar(); return; }
        if (e.Button != MouseButtons.Left || !apertado) return;
        apertado = false;
        clicou = true; ondeClicou = Rato;
        if (arrastando) { arrastando = false; Salvar(); return; }
        int id = Achar(e.Location);
        if (id == SETA && emAjustes) emAjustes = false;
        else if (id == SETA) aberto = !aberto;
        else if (id == AJUSTES) emAjustes = !emAjustes;
        else if (id == SAIR) { Close(); return; }
        else if (id == INICIAR) MudarInicio();
        else if (id == MOVEL || id == FIXO) Encaixar(id == FIXO);
        else if (id >= CANTO && id < CANTO + 3) canto = id - CANTO;
        else if (id == ANIMAR) semMovimento = !semMovimento;
        else if (id >= 0 && id < Itens)
        {
            ligado[id] = !ligado[id];
            if (id >= TECLADO && id <= FONE && ligado[id]) lerBaterias.Set();
        }
        else return;
        Salvar();
        Acordar();
    }

    // A posição de quando estava solta continua guardada em "centro", e é para lá que ela volta.
    void Encaixar(bool sim)
    {
        if (sim && canto < 0) canto = MaisPerto();
        if (sim && preso == 0) lado = canto;
        fixo = sim;
    }

    int MaisPerto()
    {
        var a = Screen.FromPoint(Point.Round(centro)).WorkingArea;
        return Math.Max(0, Math.Min(2, (int)(3 * (centro.X - a.Left) / a.Width)));
    }

    PointF Prender(PointF p)
    {
        var a = Screen.FromPoint(Point.Round(p)).WorkingArea;
        float m = Alt / 2 * S;
        return new PointF(Math.Max(a.Left + m, Math.Min(p.X, a.Right - m)), Math.Max(a.Top + m, Math.Min(p.Y, a.Bottom - m)));
    }

    // ---------- preferências ----------
    const string ChaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Arquivo { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "reator.ini"); } }

    bool Marcado(int i) { return i < Itens ? ligado[i] : i == Itens ? !semMovimento : iniciaComWindows; }

    void MudarInicio()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(ChaveRun))
            if (iniciaComWindows) k.DeleteValue("Reator", false);
            else k.SetValue("Reator", "\"" + Application.ExecutablePath + "\"");
        iniciaComWindows = !iniciaComWindows;
    }

    void Carregar()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(ChaveRun)) iniciaComWindows = k != null && k.GetValue("Reator") != null;
        if (!File.Exists(Arquivo)) return;
        foreach (string linha in File.ReadAllLines(Arquivo))
        {
            string[] p = linha.Split('=');
            int v;
            if (p.Length != 2 || !int.TryParse(p[1], out v)) continue;
            int i = Array.IndexOf(Chaves, p[0]);
            if (i >= 0) ligado[i] = v != 0;
            else if (p[0] == "x") centro.X = v;
            else if (p[0] == "y") centro.Y = v;
            else if (p[0] == "animar") semMovimento = v == 0;
            else if (p[0] == "aberto") aberto = v != 0;
            else if (p[0] == "fixo") fixo = v != 0;
            else if (p[0] == "canto") canto = Math.Max(-1, Math.Min(2, v));
        }
        centro = Prender(centro);
        if (fixo) { aberto = true; Encaixar(true); }
    }

    void Salvar()
    {
        var l = new List<string> { "x=" + (int)centro.X, "y=" + (int)centro.Y, "aberto=" + (aberto ? 1 : 0), "animar=" + (semMovimento ? 0 : 1), "fixo=" + (fixo ? 1 : 0), "canto=" + canto };
        for (int i = 0; i < Itens; i++) l.Add(Chaves[i] + "=" + (ligado[i] ? 1 : 0));
        // grava ao lado e troca no fim: se o programa cair no meio, as preferências antigas continuam lá
        string novo = Arquivo + ".novo";
        try
        {
            File.WriteAllLines(novo, l.ToArray());
            if (File.Exists(Arquivo)) File.Replace(novo, Arquivo, null); else File.Move(novo, Arquivo);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        relogio.Stop();
        bandeja.Visible = false;
        quadros.Parar();
        base.OnFormClosed(e);
    }

    // ---------- janela em camadas ----------
    [StructLayout(LayoutKind.Sequential)] struct Info { public int Size, W, H; public short Planes, Bits; public int Comp, Img, Xp, Yp, Used, Imp, Cor; }
    [StructLayout(LayoutKind.Sequential)] struct Par { public int X, Y; public Par(int x, int y) { X = x; Y = y; } }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr h, IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr h, ref Info i, uint u, out IntPtr bits, IntPtr s, uint o);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr w, IntPtr d, ref Par pos, ref Par tam, IntPtr src, ref Par p, int cor, ref int mistura, int f);

    void CriarTela()
    {
        int w = (int)Math.Ceiling(LargMax * S), h = (int)Math.Ceiling(AltMax * S);
        var i = new Info { Size = 40, W = w, H = -h, Planes = 1, Bits = 32 };
        dc = CreateCompatibleDC(IntPtr.Zero);
        dib = CreateDIBSection(dc, ref i, 0, out bits, IntPtr.Zero, 0);
        SelectObject(dc, dib);
        tela = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
        g = Graphics.FromImage(tela);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }

    void Mostrar()
    {
        g.Flush(FlushIntention.Sync);
        Esmaecer();
        var pos = new Par(janela.X, janela.Y); var tam = new Par(janela.Width, janela.Height); var zero = new Par(0, 0);
        int mistura = 0x01FF0000;        // vale a transparência de cada pixel
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref tam, dc, ref zero, 0, ref mistura, 2);
    }

    // Deixa a faixa quase transparente, menos o canto da setinha e dos pontinhos: o que se vê é o que se clica.
    int[] pixels = new int[0];
    void Esmaecer()
    {
        if (some < 0.004f) return;
        bool noInicio = fixo && lado > 1;
        int faixa = tela.Width, tudo = janela.Width;
        int solido = (int)((noInicio ? sobraE + 25 : sobraE + larg - Mix(Mix(15, 34, Math.Min(1, abre)), 25, preso)) * S); // onde o canto clicável acaba ou começa
        int de = noInicio ? solido : 0, fim = noInicio ? tudo : Math.Min(tudo, solido);
        if (fim <= de) return;
        if (pixels.Length < faixa) pixels = new int[faixa];
        for (int y = 0; y < janela.Height; y++)
        {
            IntPtr linha = new IntPtr(bits.ToInt64() + (long)y * faixa * 4);
            Marshal.Copy(linha, pixels, 0, fim);
            for (int x = de; x < fim; x++)
            {
                uint p = (uint)pixels[x];
                if (p == 0) continue;
                uint k = (uint)(256 * (1 - 0.82f * some * Math.Min(1, Math.Abs(solido - x) / (8 * S)))); // some aos poucos perto do canto
                pixels[x] = (int)(((p & 0xFF00FF) * k >> 8 & 0xFF00FF) | ((p >> 8 & 0xFF00FF) * k & 0xFF00FF00));
            }
            Marshal.Copy(pixels, 0, linha, fim);
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct Canto { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Canto c);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);

    // Área de trabalho, Alt+Tab, Visão de Tarefas e menu Iniciar cobrem o monitor, mas não são jogo.
    static readonly string[] DoWindows = { "Progman", "WorkerW", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "ForegroundStaging", "Windows.UI.Core.CoreWindow" };

    // Só conta se for no monitor em que o Reator está.
    bool TelaCheia()
    {
        IntPtr h = GetForegroundWindow(); Canto c;
        if (h == IntPtr.Zero || !GetWindowRect(h, out c)) return false;
        if ((GetWindowLong(h, -16) & 0xC00000) == 0xC00000) return false;    // tem barra de título: é só uma janela maximizada
        var classe = new System.Text.StringBuilder(32); GetClassName(h, classe, 32);
        if (Array.IndexOf(DoWindows, classe.ToString()) >= 0) return false;
        Rectangle m = Screen.FromPoint(Point.Round(centro)).Bounds;
        return c.L <= m.Left && c.T <= m.Top && c.R >= m.Right && c.B >= m.Bottom;
    }

    static Icon IconeBandeja()
    {
        using (var r = new Reator(false))
        using (var b = r.Retrato(32)) return Icon.FromHandle(b.GetHicon());
    }

    Bitmap Retrato(int px)
    {
        g.ResetTransform(); g.ResetClip(); g.Clear(Color.Transparent);
        float k = px / 26f; g.ScaleTransform(k, k); fase = 1;
        valor[CPU] = 0.7;
        using (var b = new SolidBrush(Fundo)) Disco(b, 13, 13, 13);
        g.TranslateTransform(-3.25f, -3.25f); g.ScaleTransform(1.25f, 1.25f);
        Nucleo(13, 13, Azul);
        g.Flush(FlushIntention.Sync);
        return tela.Clone(new Rectangle(0, 0, px, px), PixelFormat.Format32bppArgb);
    }

#if FOTO
    // Só para conferir o visual: desenha estados fixos em PNG, com valores inventados.
    public static void Fotografar(string pasta)
    {
        var r = new Reator(false);
        Action<string, double, double, double, float, float> foto = delegate(string nome, double c, double gp, double m, float ab, float aj)
        {
            r.valor[0] = c; r.valor[1] = gp; r.valor[2] = m; r.larg = 0; r.mic = 1; r.mudo = nome[0] % 2; r.abre = ab; r.perto = nome.EndsWith("mouse") || aj > 0; r.dicas = r.perto ? 1 : 0; r.some = nome.EndsWith("mouse") ? 1 : 0; r.ajuste = aj; r.aberto = ab > 0.5f; r.emAjustes = aj > 0.5f; r.fase = 1.2;
            for (int i = 0; i < r.chave.Length; i++) r.chave[i] = r.Marcado(i) ? 1 : 0;
            r.fixo = nome.Contains("fixo"); r.preso = r.fixo ? 1 : 0; r.canto = nome.Contains("esq") ? 0 : nome.Contains("centro") ? 1 : 2; r.lado = r.canto; r.Desenhar(); r.g.Flush(FlushIntention.Sync); r.Esmaecer();
            // o mesmo estado sobre página branca, tela escura, fundo colorido, metade de cada e, por último, sem desfoque (tela cheia)
            int lw = r.janela.Width + 24, lh = r.janela.Height + 24;
            using (var b = new Bitmap(lw, lh * 5))
            using (var gg = Graphics.FromImage(b))
            using (var f = new Font("Segoe UI", 13, GraphicsUnit.Pixel))
            using (var escuro = new SolidBrush(Color.FromArgb(24, 25, 28)))
            using (var cores = new LinearGradientBrush(new Rectangle(0, 0, lw, lh), Color.FromArgb(255, 120, 60), Color.FromArgb(60, 90, 220), 0f))
            {
                for (int k = 0; k < 5; k++)
                {
                    gg.ResetTransform(); gg.TranslateTransform(0, k * lh);
                    gg.FillRectangle(k == 0 ? Brushes.White : k == 1 || k == 3 ? escuro : (Brush)cores, 0, 0, lw, lh);
                    if (k == 3) gg.FillRectangle(Brushes.White, 0, 0, lw / 2, lh);
                    for (int y = 2; y < lh - 10; y += 19) gg.DrawString("O texto de uma página qualquer passando por trás da faixa para ver se ainda dá para ler os números sem esforço nenhum aqui", f, k == 0 ? Brushes.Black : Brushes.Gainsboro, new RectangleF(4, y, 2000, 20));
                    gg.Flush(FlushIntention.Sync);
                    var p = new int[lw * lh];
                    var d = b.LockBits(new Rectangle(0, k * lh, lw, lh), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                    Marshal.Copy(d.Scan0, p, 0, p.Length); b.UnlockBits(d);
                    r.placa = k == 4 ? null : Vidro.Exemplo(p, lw, lh, new Rectangle(r.janela.X - 12, r.janela.Y - 12, lw, lh));
                    r.Desenhar(); r.g.Flush(FlushIntention.Sync); r.Esmaecer();
                    gg.DrawImage(r.tela, new Rectangle(12, 12, r.janela.Width, r.janela.Height), new Rectangle(0, 0, r.janela.Width, r.janela.Height), GraphicsUnit.Pixel);
                }
                r.placa = null;
                b.Save(Path.Combine(pasta, nome + ".png"), ImageFormat.Png);
            }
        };
        r.baterias[0] = new Bateria { Presente = true, Nivel = 98, Quando = DateTime.Now };
        r.ligado[FPS] = true; r.fps = 196;
        foto("1-fechado", .32, .14, .48, 0, 0);
        foto("2-meio", .32, .14, .48, .5f, 0);
        foto("3-aberto", .32, .14, .48, 1, 0);
        foreach (string onde in new[] { "esq", "centro", "dir" })
        {
            foto("3-fixo-" + onde, .32, .14, .48, 1, 0);
            foto("3-fixo-" + onde + "-mouse", .32, .14, .48, 1, 0);
        }
        foto("6-ajustes-fixo", .32, .14, .48, 1, 1);
        foto("3-aberto-mouse", .32, .14, .48, 1, 0);
        foto("2-fechado-mouse", .32, .14, .48, 0, 0);
        r.baterias[0] = new Bateria { Presente = true, Nivel = 18, Quando = DateTime.Now.AddMinutes(-40) };
        r.baterias[2] = new Bateria { Presente = true, Nivel = 100, Quando = DateTime.Now };
        r.baterias[1] = new Bateria { Presente = true, Nivel = 64, Carregando = true, Quando = DateTime.Now };
        foto("4-pesado", .97, .74, .88, 1, 0);
        foto("5-fechado-pesado", .97, .74, .88, 0, 0);
        r.ligado[GPU] = false;
        foto("6-ajustes", .32, .14, .48, 1, 1);
        for (int i = 1; i < MIC; i++) r.ligado[i] = false;
        foto("7-so-cpu", .47, 0, 0, 0, 0);
        foto("8-so-cpu-aberto", 1, 0, 0, 1, 0);
        for (int i = 0; i < Itens; i++) r.ligado[i] = true;
        foto("9-tudo", 1, 1, .97, 1, 0);

        using (var b = r.Retrato(256))
        using (var png = new MemoryStream())
        using (var f = new BinaryWriter(File.Create(Path.Combine(pasta, "reator.ico"))))
        {
            b.Save(png, ImageFormat.Png);
            f.Write((short)0); f.Write((short)1); f.Write((short)1);
            f.Write(0); f.Write((short)1); f.Write((short)32); f.Write((int)png.Length); f.Write(22);
            f.Write(png.ToArray());
        }
    }
#endif
}
