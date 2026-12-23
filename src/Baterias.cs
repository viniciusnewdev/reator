using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

class Bateria
{
    public bool Presente;      // o aparelho ou o receptor dele está no PC
    public int Nivel = -1;     // -1 = nunca lido
    public bool Carregando;
    public DateTime Quando;    // hora da última leitura real
}

// Bateria de teclado, mouse e fone, por receptor USB ou Bluetooth.
//
// Regras: só perguntas de leitura, só a marcas da lista e só no canal exato de cada protocolo.
// Nunca grava configuração. Aparelho desconhecido não recebe nada. Em especial, o receptor de fone
// 040B:0897 (Havit Fuxi-H3, Redragon H510...) não informa bateria e usa o canal para firmware.
//
// Protocolos: ver CREDITOS.md.
class Baterias
{
    public const int Teclado = 0, Mouse = 1, Fone = 2;
    const int Nenhum = -1;

    readonly Bateria[] atual = { new Bateria(), new Bateria(), new Bateria() };
    Bateria[] nova;
    readonly string[] dono = new string[3];   // receptor que deu a última leitura de cada tipo
    string lendo;

    // Quem não responde é perguntado cada vez menos, para não ficar acordando aparelho parado.
    class Silencio { public int Faltas; public DateTime Volta; }
    readonly Dictionary<string, Silencio> silencio = new Dictionary<string, Silencio>();

    public void Recomecar() { silencio.Clear(); }

    // Uma rodada completa: lista os aparelhos uma vez e pergunta só aos conhecidos e pedidos.
    public Bateria[] Ler(bool[] quero)
    {
        nova = new[] { new Bateria(), new Bateria(), new Bateria() };
        List<Canal> canais = Hid.Listar(new HashSet<int> { 0x3554, 0x41E4, 0x373B, 0x046D, 0x1532, 0x1038, 0x03F0 });

        bool mouseNoCabo = canais.Exists(delegate(Canal c) { return Array.IndexOf(CabosCompx, c.Id) >= 0; });
        foreach (Canal c in canais)
        {
            if (c.E(0xFF02, 2) && c.In == 20 && c.Out == 20 && Array.IndexOf(TecladosBy, c.Id) >= 0) Tentar(c, quero, Teclado, LerBy);
            else if (c.E(0xFF02, 2) && c.In == 17 && c.Out == 17 && (c.Vid == 0x3554 || c.Vid == 0x373B) && !mouseNoCabo) Tentar(c, quero, Mouse, LerCompx);
            else if (c.Vid == 0x046D && c.In == 20 && c.Out == 20 && (c.E(0xFF00, 2) || c.E(0xFF43, 0x0202) || c.E(0xFF43, 0x0302))) Tentar(c, quero, Nenhum, LerLogitech);
            else if (c.Vid == 0x1532 && c.Feature == 91 && Razer.ContainsKey(c.Pid)) Tentar(c, quero, c.Pid >= 0x200 ? Teclado : Mouse, LerRazer);
            else
                foreach (Fones f in TabelaFones)
                    if (f.Serve(c)) { Tentar(c, quero, Fone, f.Ler); break; }
        }
        lendo = null;
        try { Bluetooth.Ler(delegate(int tipo, int nivel) { if (quero[tipo]) Anotar(tipo, nivel, false); }); }
        catch (EntryPointNotFoundException) { }

        for (int i = 0; i < 3; i++)
        {
            Bateria n = nova[i], a = atual[i];
            // presente, mas calado: mantém a última leitura real, que a tela mostra apagada quando envelhece
            if (n.Presente && n.Nivel < 0) { n.Nivel = a.Nivel; n.Quando = a.Quando; }
            atual[i] = n;
        }
        return (Bateria[])atual.Clone();
    }

    void Tentar(Canal c, bool[] quero, int tipo, Func<Canal, bool> ler)
    {
        if (tipo == Nenhum ? !(quero[Teclado] || quero[Mouse] || quero[Fone]) : !quero[tipo]) return;
        if (tipo != Nenhum) nova[tipo].Presente = true;
        lendo = c.Caminho;
        for (int i = 0; i < 3; i++) if (dono[i] == lendo) nova[i].Presente = true;
        Silencio s;
        if (silencio.TryGetValue(c.Caminho, out s) && DateTime.Now < s.Volta) return;
        if (ler(c)) { silencio.Remove(c.Caminho); return; }
        if (s == null) silencio[c.Caminho] = s = new Silencio();
        s.Faltas++;
        if (s.Faltas >= 3) s.Volta = DateTime.Now.AddMinutes(Math.Min(60, 5 << Math.Min(4, s.Faltas - 2)));
    }

    // Com dois aparelhos do mesmo tipo, fica o que tem menos bateria.
    bool Anotar(int tipo, int nivel, bool carregando)
    {
        if (tipo == Nenhum || nivel < 1 || nivel > 100) return false;
        Bateria n = nova[tipo];
        n.Presente = true;
        if (n.Nivel >= 0 && n.Nivel <= nivel) return true;
        n.Nivel = nivel; n.Carregando = carregando; n.Quando = DateTime.Now; dono[tipo] = lendo;
        return true;
    }

    static byte Soma(byte[] b, int n) { int s = 0; for (int i = 0; i < n; i++) s += b[i]; return (byte)s; }

    // ---------- teclados "BY": Aula F75/F87/F99, MCHOSE, Redragon Horus ----------
    // Relatório 0x13, comando 0x4A, soma no byte 19. Nível no byte 5, carga no byte 6.
    static readonly int[] TecladosBy = { Canal.Par(0x3554, 0xFA09), Canal.Par(0x41E4, 0x2001), Canal.Par(0x41E4, 0x2004) };

    bool LerBy(Canal c)
    {
        var q = new byte[20]; q[0] = 0x13; q[1] = 0x4A; q[19] = Soma(q, 19);
        byte[] r = Hid.Perguntar(c, q, 3, 1300, delegate(byte[] b)
        {
            return b[0] == 0x13 && (b[1] & 0x7F) == 0x4A && Soma(b, 19) == b[19] && b[5] >= 1 && b[5] <= 100;
        });
        return r != null && Anotar(Teclado, r[5], (r[6] & 0xF0) != 0 && (r[6] & 0x0F) == 0);
    }

    // ---------- mouses CompX: VXE, ATK, VGN ----------
    // Relatório 0x08, verificação 0x55 - soma. Comando 3 = mouse ligado, 4 = bateria.
    // No cabo o mouse não aparece: a faixa só mostra o que está sem fio.
    static readonly int[] CabosCompx = { Canal.Par(0x3554, 0xF58F), Canal.Par(0x3554, 0xF58C), Canal.Par(0x3554, 0xF506), Canal.Par(0x373B, 0x1272), Canal.Par(0x373B, 0x103F) };

    bool LerCompx(Canal c)
    {
        byte[] r = Compx(c, 3);
        if (r == null || r[6] != 1) return false;
        r = Compx(c, 4);
        return r != null && Anotar(Mouse, r[6], r[7] == 1);
    }

    static byte[] Compx(Canal c, byte comando)
    {
        var q = new byte[17]; q[0] = 0x08; q[1] = comando; q[16] = (byte)(0x55 - Soma(q, 16));
        return Hid.Perguntar(c, q, 2, 500, delegate(byte[] b) { return b[0] == 0x08 && b[1] == comando && (byte)(0x55 - Soma(b, 16)) == b[16]; });
    }

    // ---------- Logitech HID++ 2.0 ----------
    // 11 <aparelho> <índice da função> <função << 4 | id> ... Um receptor guarda até seis aparelhos; 0xFF é ligação direta.
    bool LerLogitech(Canal c)
    {
        bool leu = false;
        foreach (byte slot in new byte[] { 1, 2, 3, 4, 5, 6, 0xFF })
        {
            if (slot == 0xFF && leu) break;
            int nivel; bool carga;
            if (!BateriaLogitech(c, slot, out nivel, out carga)) continue;
            int tipo = TipoLogitech(c, slot);
            if (tipo != Nenhum) leu |= Anotar(tipo, nivel, carga);
        }
        return leu;
    }

    static byte[] Logi(Canal c, byte slot, byte indice, int funcao, int p0, int p1)
    {
        const int Id = 0x0B;
        byte f = (byte)(funcao << 4 | Id);
        var q = new byte[20]; q[0] = 0x11; q[1] = slot; q[2] = indice; q[3] = f; q[4] = (byte)p0; q[5] = (byte)p1;
        byte[] r = Hid.Perguntar(c, q, 1, 350, delegate(byte[] b)
        {
            return b[0] == 0x11 && b[1] == slot && (b[2] == indice && b[3] == f || (b[2] == 0xFF || b[2] == 0x8F) && b[3] == indice && b[4] == f);
        });
        return r == null || r[2] != indice ? null : r;
    }

    // Procura a função de bateria que o aparelho tiver: 1004 (nova), 1000 (antiga) ou 1001 (tensão).
    static bool BateriaLogitech(Canal c, byte slot, out int nivel, out bool carga)
    {
        nivel = -1; carga = false;
        foreach (int func in new[] { 0x1004, 0x1000, 0x1001 })
        {
            byte[] r = Logi(c, slot, 0, 0, func >> 8, func & 0xFF);
            if (r == null) return false;       // vaga vazia ou aparelho dormindo
            if (r[4] == 0) continue;           // não tem esta função
            r = Logi(c, slot, r[4], func == 0x1004 ? 1 : 0, 0, 0);
            if (r == null) return false;
            int a = r[4], b = r[5], e = r[6];
            if (func == 0x1001)
            {
                carga = (e & 0x80) != 0 && (e & 7) < 2;
                nivel = PorTensao(a << 8 | b);
                return true;
            }
            if (func == 0x1004 && a == 0) a = (b & 8) != 0 ? 100 : (b & 4) != 0 ? 50 : (b & 2) != 0 ? 20 : (b & 1) != 0 ? 5 : 0;
            carga = e == 1 || e == 2 || e == 3 || func == 0x1000 && e == 4;
            nivel = e == 3 ? 100 : a;
            return true;
        }
        return false;
    }

    // Função 0005: 0 = teclado, 3 = mouse, 5 = trackball, 8 = fone.
    static int TipoLogitech(Canal c, byte slot)
    {
        byte[] r = Logi(c, slot, 0, 0, 0x00, 0x05);
        if (r == null || r[4] == 0) return Nenhum;
        r = Logi(c, slot, r[4], 2, 0, 0);
        if (r == null) return Nenhum;
        return r[4] == 0 ? Teclado : r[4] == 3 || r[4] == 5 ? Mouse : r[4] == 8 ? Fone : Nenhum;
    }

    static int PorTensao(int mv)
    {
        int[] v = { 4190, 4060, 3980, 3920, 3870, 3830, 3790, 3760, 3730, 3690, 3500 }, p = { 100, 90, 80, 70, 60, 50, 40, 30, 20, 10, 0 };
        if (mv >= v[0]) return 100;
        for (int i = 1; i < v.Length; i++) if (mv >= v[i]) return p[i] + (mv - v[i]) * (p[i - 1] - p[i]) / (v[i - 1] - v[i]);
        return 0;
    }

    // ---------- Razer ----------
    // Relatório de 90 bytes; a transação muda por modelo. Só os modelos sem fio, pela lista do OpenRazer.
    static readonly Dictionary<int, byte> Razer = TabelaRazer();

    static Dictionary<int, byte> TabelaRazer()
    {
        var d = new Dictionary<int, byte>();
        foreach (int p in new[] { 0x62, 0x77, 0x88, 0x90, 0x94, 0x9A, 0x9C, 0x9F, 0xA6, 0xA8, 0xAB, 0xB0, 0xB3, 0xB4, 0xB7, 0xB8, 0xB9, 0xBF, 0xC1, 0xC3, 0xC5, 0xC8, 0xCD, 0xD1, 0xD4, 0xD7, 0xDB, 0xDF, 0xE0, 0xE3, 0xE6, 0xE8, 0xEA }) d[p] = 0x1F;
        foreach (int p in new[] { 0x25, 0x45, 0x7B, 0x83 }) d[p] = 0xFF;
        foreach (int p in new[] { 0x5A, 0x6F, 0x72, 0x7D }) d[p] = 0x3F;
        foreach (int p in new[] { 0x25C, 0x271, 0x290, 0x296, 0x2BA, 0x2D2, 0x2D5 }) d[p] = 0x9F;
        return d;
    }

    bool LerRazer(Canal c)
    {
        int nivel = PerguntarRazer(c, 0x80);
        if (nivel <= 0) return false;          // 0 = o receptor respondeu por um aparelho dormindo
        return Anotar(c.Pid >= 0x200 ? Teclado : Mouse, Math.Max(1, (nivel * 100 + 127) / 255), PerguntarRazer(c, 0x84) == 1);
    }

    static int PerguntarRazer(Canal c, byte comando)
    {
        var q = new byte[91];                  // byte 0 = número do relatório
        q[2] = Razer[c.Pid]; q[6] = 2; q[7] = 7; q[8] = comando;
        for (int i = 3; i < 89; i++) q[89] ^= q[i];
        using (SafeFileHandle h = Hid.Abrir(c.Caminho, 0, 0))
        {
            if (h.IsInvalid) return -1;
            for (int envio = 0; envio < 3; envio++)
            {
                if (!Hid.HidD_SetFeature(h, q, q.Length)) return -1;
                for (int i = 0; i < 6; i++)
                {
                    Thread.Sleep(40);
                    var r = new byte[91];
                    if (!Hid.HidD_GetFeature(h, r, r.Length)) return -1;
                    if (r[1] == 0 || r[1] == 1) continue;                      // ainda processando
                    if (r[7] != 7 || r[8] != comando) break;                   // resposta de outro programa: pergunta de novo
                    return r[1] == 2 ? r[10] : -1;
                }
            }
        }
        return -1;
    }

    // ---------- fones com pergunta única: SteelSeries e HyperX ----------
    class Fones
    {
        readonly int vid, pagina, uso, mi; readonly int[] pids; readonly byte[] pergunta;
        readonly Func<byte[], int, int> nivel;     // resposta e modelo -> 1 a 100, 0 = desligado, -1 = não é a resposta
        readonly Predicate<byte[]> carregando;
        public Baterias Dono;

        public Fones(int vid, int[] pids, int pagina, int uso, int mi, byte[] pergunta, Func<byte[], int, int> nivel, Predicate<byte[]> carregando)
        { this.vid = vid; this.pids = pids; this.pagina = pagina; this.uso = uso; this.mi = mi; this.pergunta = pergunta; this.nivel = nivel; this.carregando = carregando; }

        public bool Serve(Canal c) { return c.Vid == vid && c.E(pagina, uso) && (mi < 0 || c.Mi == mi) && Array.IndexOf(pids, c.Pid) >= 0 && c.Out >= pergunta.Length; }

        public bool Ler(Canal c)
        {
            byte[] r = Hid.Perguntar(c, pergunta, 1, 1500, delegate(byte[] b) { return nivel(SemZero(b), c.Pid) >= 0; });
            if (r == null) return false;
            r = SemZero(r);
            return Dono.Anotar(Fone, nivel(r, c.Pid), carregando != null && carregando(r));
        }

        // Relatório sem número chega com um zero na frente.
        static byte[] SemZero(byte[] b)
        {
            if (b[0] != 0) return b;
            var r = new byte[b.Length - 1]; Array.Copy(b, 1, r, 0, r.Length); return r;
        }
    }

    static int Escala(int v, int max) { return v > max ? -1 : Math.Max(1, v * 100 / max); }
    static int Pct(int v) { return v > 100 ? 0 : v; }
    static readonly int[] NovaDegraus = { 0x2202, 0x2206, 0x220A, 0x223A, 0x227A, 0x22A4 };

    readonly Fones[] TabelaFones;

    public Baterias()
    {
        const int Steel = 0x1038, Hp = 0x03F0;
        TabelaFones = new[]
        {
            // Arctis 7+
            new Fones(Steel, new[] { 0x220E, 0x2212, 0x2216, 0x2236 }, 0xFFC0, 1, 3, new byte[] { 0, 0xB0 },
                delegate(byte[] f, int p) { return f[0] != 0xB0 ? -1 : f[1] == 1 ? 0 : Escala(f[2], 4); }, delegate(byte[] f) { return f[3] == 1; }),
            // Arctis Nova 3P e 5
            new Fones(Steel, new[] { 0x2269, 0x226D, 0x2232, 0x2253, 0x2255, 0x2264 }, 0xFFC0, 1, 3, new byte[] { 0, 0xB0 },
                delegate(byte[] f, int p) { return f[0] != 0xB0 ? -1 : f[1] == 2 ? 0 : Pct(f[3]); }, delegate(byte[] f) { return f[4] == 1; }),
            // Arctis Nova 7
            new Fones(Steel, new[] { 0x2202, 0x2206, 0x223A, 0x2258, 0x227A, 0x227E, 0x229E, 0x22A1, 0x22A4, 0x22A5, 0x22A9, 0x22AD, 0x220A, 0x22A7, 0x2298 }, 0xFFC0, 1, 3, new byte[] { 0, 0xB0 },
                delegate(byte[] f, int p) { return f[0] != 0xB0 ? -1 : f[3] == 0 ? 0 : Array.IndexOf(NovaDegraus, p) >= 0 ? Escala(f[2], 4) : Pct(f[2]); }, delegate(byte[] f) { return f[3] == 1 || f[3] == 2; }),
            // Arctis Nova Pro Wireless
            new Fones(Steel, new[] { 0x12E0, 0x12E5, 0x225D }, 0xFFC0, 1, 4, new byte[] { 6, 0xB0 },
                delegate(byte[] f, int p) { return f[0] != 6 || f[1] != 0xB0 || f.Length < 16 ? -1 : f[15] == 1 ? 0 : Escala(f[6], 8); }, delegate(byte[] f) { return f[15] == 2; }),
            // HyperX Cloud II Wireless e Cloud Stinger 2
            new Fones(Hp, new[] { 0x0696, 0x018B, 0x0D93 }, 0xFF90, 0x0303, -1, new byte[] { 6, 0xFF, 0xBB, 2 },
                delegate(byte[] f, int p) { return f[0] != 6 || f[1] != 0xFF || f[2] != 0xBB || f[3] != 2 ? -1 : Pct(f[7]); }, null),
            // HyperX Cloud III Wireless
            new Fones(Hp, new[] { 0x05B7, 0x0C9D, 0x0FCC }, 0xFF13, 1, -1, new byte[] { 0x66, 0x89 },
                delegate(byte[] f, int p) { return f[0] != 0x66 || f[1] != 0x89 ? -1 : Pct(f[4]); }, null),
            // HyperX Cloud III S Wireless
            new Fones(Hp, new[] { 0x06BE, 0x02CC }, 0x01C0, 1, -1, new byte[] { 0x0C, 2, 3, 1, 0, 6 },
                delegate(byte[] f, int p) { return f[0] != 0x0C || f[5] != 6 ? -1 : Pct(f[6]); }, null),
        };
        foreach (Fones f in TabelaFones) f.Dono = this;
    }
}

// Bateria que o próprio Windows já conhece dos aparelhos Bluetooth conectados. Vale para qualquer marca e não envia nada.
static class Bluetooth
{
    [StructLayout(LayoutKind.Sequential)] struct Chave { public Guid Grupo; public uint Id; public Chave(string g, uint i) { Grupo = new Guid(g); Id = i; } }
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int n, string filtro, uint f);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filtro, char[] b, int n, uint f);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint no, string id, uint f);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(uint no, ref Chave k, out uint tipo, byte[] b, ref int n, uint f);

    static readonly Chave Carga = new Chave("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2), Conectado = new Chave("83DA6326-97A6-4088-9453-A1923F573B29", 15),
                          Conjunto = new Chave("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);
    const string Radio = "{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}", Sistema = "{4d36e97d-e325-11ce-bfc1-08002be10318}",
                 Sons = "{c166523c-fe0c-4a94-a586-f1a80cfbbf3e}", Teclados = "{4d36e96b-e325-11ce-bfc1-08002be10318}", Mouses = "{4d36e96f-e325-11ce-bfc1-08002be10318}";

    static byte[] Valor(uint no, Chave k)
    {
        uint tipo; int n = 64; var b = new byte[n];
        if (CM_Get_DevNode_PropertyW(no, ref k, out tipo, b, ref n, 0) != 0 || n < 1) return null;
        Array.Resize(ref b, n); return b;
    }

    static IEnumerable<KeyValuePair<string, uint>> Nos(string classe)
    {
        int n; const uint Classe = 0x200, Presente = 0x100;
        if (CM_Get_Device_ID_List_SizeW(out n, classe, Classe | Presente) != 0 || n < 2) yield break;
        var b = new char[n];
        if (CM_Get_Device_ID_ListW(classe, b, n, Classe | Presente) != 0) yield break;
        foreach (string id in new string(b).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries))
        {
            uint no; if (CM_Locate_DevNodeW(out no, id, 0) == 0) yield return new KeyValuePair<string, uint>(id, no);
        }
    }

    static Guid DoConjunto(uint no) { byte[] b = Valor(no, Conjunto); return b != null && b.Length == 16 ? new Guid(b) : Guid.Empty; }

    public static void Ler(Action<int, int> achou)
    {
        var radio = new List<KeyValuePair<string, uint>>(Nos(Radio));
        if (radio.Count == 0) return; // PC sem Bluetooth

        // Um aparelho físico vira vários "nós" no Windows; o conjunto liga todos eles e diz o que o aparelho é.
        var tipos = new Dictionary<Guid, int>();
        foreach (var k in Nos(Sons)) tipos[DoConjunto(k.Value)] = Baterias.Fone;
        foreach (var k in Nos(Teclados)) tipos[DoConjunto(k.Value)] = Baterias.Teclado;
        foreach (var k in Nos(Mouses)) tipos[DoConjunto(k.Value)] = Baterias.Mouse;
        tipos.Remove(Guid.Empty);

        var porEndereco = new Dictionary<string, uint>();
        foreach (var k in radio)
        {
            Match m = Regex.Match(k.Key, @"^BTHENUM\\DEV_([0-9A-F]{12})\\", RegexOptions.IgnoreCase);
            if (m.Success) porEndereco[m.Groups[1].Value.ToUpperInvariant()] = k.Value;
            int tipo;
            if (tipos.TryGetValue(DoConjunto(k.Value), out tipo)) Entregar(k.Value, k.Value, tipo, achou);
        }
        // Fones: o Windows guarda a bateria no serviço de viva-voz, e a conexão no aparelho.
        foreach (var k in Nos(Sistema))
        {
            Match m = Regex.Match(k.Key, @"^BTHENUM\\.*&([0-9A-F]{12})_C[0-9A-F]+$", RegexOptions.IgnoreCase);
            uint aparelho;
            if (m.Success && porEndereco.TryGetValue(m.Groups[1].Value.ToUpperInvariant(), out aparelho)) Entregar(k.Value, aparelho, Baterias.Fone, achou);
        }
    }

    static void Entregar(uint comCarga, uint aparelho, int tipo, Action<int, int> achou)
    {
        byte[] carga = Valor(comCarga, Carga), ligado = Valor(aparelho, Conectado);
        if (carga != null && (ligado == null || ligado[0] != 0)) achou(tipo, carga[0]);
    }
}

// Um canal HID de um aparelho USB.
class Canal
{
    public string Caminho;
    public int Vid, Pid, Mi = -1, Pagina, Uso, In, Out, Feature;
    public int Id { get { return Par(Vid, Pid); } }
    public static int Par(int vid, int pid) { return vid << 16 | pid; }
    public bool E(int pagina, int uso) { return Pagina == pagina && Uso == uso; }
}

static class Hid
{
    [StructLayout(LayoutKind.Sequential)] struct Interface { public int Size; public Guid Classe; public int Flags; public IntPtr Res; }
    [StructLayout(LayoutKind.Sequential)]
    struct Caps
    {
        public ushort Usage, Page, In, Out, Feature;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Resto;
    }
    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out Caps c);
    [DllImport("hid.dll")] static extern bool HidD_FlushQueue(SafeFileHandle h);
    [DllImport("hid.dll")] public static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("hid.dll")] public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int f);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref Interface o);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref Interface d, IntPtr b, int n, out int need, IntPtr x);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr x, uint c, uint f, IntPtr t);

    static readonly Regex Nome = new Regex(@"vid_([0-9a-f]{4})&pid_([0-9a-f]{4})(?:&mi_([0-9a-f]{2}))?", RegexOptions.IgnoreCase);

    public static SafeFileHandle Abrir(string caminho, uint acesso, uint modo) { return CreateFile(caminho, acesso, 3, IntPtr.Zero, 3, modo, IntPtr.Zero); }

    // Canais dos fabricantes pedidos. Os outros aparelhos não são nem abertos; estes, sem pedir leitura nem escrita.
    public static List<Canal> Listar(HashSet<int> fabricantes)
    {
        var achados = new List<Canal>();
        Guid g; HidD_GetHidGuid(out g);
        IntPtr lista = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
        try
        {
            var d = new Interface(); d.Size = Marshal.SizeOf(typeof(Interface));
            for (int i = 0; SetupDiEnumDeviceInterfaces(lista, IntPtr.Zero, ref g, i, ref d); i++)
            {
                int n;
                SetupDiGetDeviceInterfaceDetail(lista, ref d, IntPtr.Zero, 0, out n, IntPtr.Zero);
                if (n <= 0) continue;
                IntPtr b = Marshal.AllocHGlobal(n);
                string caminho = null;
                Marshal.WriteInt32(b, 8);
                if (SetupDiGetDeviceInterfaceDetail(lista, ref d, b, n, out n, IntPtr.Zero))
                    caminho = Marshal.PtrToStringUni(new IntPtr(b.ToInt64() + 4));
                Marshal.FreeHGlobal(b);
                Match m = caminho == null ? Match.Empty : Nome.Match(caminho);
                if (!m.Success) continue;
                var c = new Canal { Caminho = caminho, Vid = Convert.ToInt32(m.Groups[1].Value, 16), Pid = Convert.ToInt32(m.Groups[2].Value, 16) };
                if (!fabricantes.Contains(c.Vid)) continue;
                if (m.Groups[3].Success) c.Mi = Convert.ToInt32(m.Groups[3].Value, 16);

                using (SafeFileHandle h = Abrir(caminho, 0, 0))
                {
                    IntPtr p;
                    if (h.IsInvalid || !HidD_GetPreparsedData(h, out p)) continue;
                    Caps k; HidP_GetCaps(p, out k); HidD_FreePreparsedData(p);
                    c.Pagina = k.Page; c.Uso = k.Usage; c.In = k.In; c.Out = k.Out; c.Feature = k.Feature;
                    achados.Add(c);
                }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(lista); }
        return achados;
    }

    // Envia a pergunta e espera a resposta que "valida" reconhecer; os outros relatórios são ignorados.
    public static byte[] Perguntar(Canal c, byte[] pergunta, int tentativas, int esperaMs, Predicate<byte[]> valida)
    {
        var q = new byte[c.Out]; Array.Copy(pergunta, q, pergunta.Length);
        try
        {
            using (SafeFileHandle h = Abrir(c.Caminho, 0xC0000000, 0x40000000))
            {
                if (h.IsInvalid) return null;
                HidD_FlushQueue(h);
                using (var fs = new FileStream(h, FileAccess.ReadWrite, 1, true))
                {
                    var buf = new byte[c.In];
                    IAsyncResult lendo = fs.BeginRead(buf, 0, buf.Length, null, null);
                    for (int t = 0; t < tentativas; t++)
                    {
                        fs.Write(q, 0, q.Length);
                        int fim = Environment.TickCount + esperaMs;
                        for (int falta = esperaMs; falta > 0; falta = fim - Environment.TickCount)
                        {
                            if (!lendo.AsyncWaitHandle.WaitOne(falta)) break;
                            if (fs.EndRead(lendo) == buf.Length && valida(buf)) return buf;
                            buf = new byte[c.In];
                            lendo = fs.BeginRead(buf, 0, buf.Length, null, null);
                        }
                    }
                }
            }
        }
        catch (IOException) { }                 // receptor removido no meio
        catch (UnauthorizedAccessException) { }
        return null;
    }
}
