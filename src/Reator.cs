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
    const float Alt = 26, RNucleo = 9.5f, LinhaAj = 24, LargAj = 172;
    const float LargMax = 640, AltMax = 320;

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
    float passo;                         // 0 = fechada, 1 = aberta, em ritmo constante; "abre" é o mesmo com arranque e freio
    float abre, ajuste, realce, larg, alt, alvoW, alvoH, mic, mudo, some;
    bool aberto, emAjustes, iniciaComWindows, semMovimento;
    volatile bool telaCheia;             // jogo ou vídeo ocupando o monitor inteiro
    PointF centro;                       // centro do reator fechado, em pixels da tela
    float S = 1;
    int sobre = -1;                      // área sob o mouse
    readonly List<KeyValuePair<int, RectangleF>> areas = new List<KeyValuePair<int, RectangleF>>();
    const int SETA = 100, AJUSTES = 101, INICIAR = 102, SAIR = 103, CORPO = 104, ANIMAR = 105;

    readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer();
    System.Threading.Timer leitor;
    readonly AutoResetEvent lerBaterias = new AutoResetEvent(true);
    NotifyIcon bandeja;
    int ultimoTick;
    double fase;

    // ---------- tela ----------
    IntPtr dc, dib;
    Bitmap tela;
    Graphics g;
    Rectangle janela;

    static readonly Color Fundo = Color.FromArgb(9, 14, 21), Texto = Color.FromArgb(232, 242, 250), Apagado = Color.FromArgb(134, 152, 170);
    static readonly Color Azul = Color.FromArgb(104, 214, 255), Ambar = Color.FromArgb(255, 178, 62), Vermelho = Color.FromArgb(255, 72, 62);
    readonly Font fTexto = Fonte("Segoe UI", 12), fValor = Fonte("Segoe UI Semibold", 12), fMiudo = Fonte("Segoe UI", 12);
    static readonly StringFormat Tipo = new StringFormat(StringFormat.GenericTypographic);

    static Font Fonte(string nome, float px) { return new Font(nome, px, FontStyle.Regular, GraphicsUnit.Pixel); }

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
        passo = abre = aberto ? 1 : 0;
        for (int i = 0; i < chave.Length; i++) chave[i] = Marcado(i) ? 1 : 0;

        bandeja = new NotifyIcon { Text = "Reator", Icon = IconeBandeja(), Visible = true };
        bandeja.MouseClick += delegate { aberto = true; Salvar(); Acordar(); };

        ultimoTick = Environment.TickCount;
        relogio.Tick += delegate { Quadro(); };
        leitor = new System.Threading.Timer(delegate { Medir(); }, null, 0, Timeout.Infinite);
        var t = new Thread(CuidarDasBaterias) { IsBackground = true, Name = "baterias" };
        t.Start();
        new Thread(OuvirDiscord) { IsBackground = true, Name = "discord" }.Start();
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
    // não enxerga o jogo em tela cheia (notebook com duas placas), quem conta é o Windows.
    int LerFps()
    {
        if (!ligado[FPS]) { quadros.Parar(); return -1; }
        int n = quadrosAmd.Ler();
        return n >= 0 || quadrosAmd.Disponivel && !telaCheia ? n : quadros.Ler();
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
        bandeja.ShowBalloonTip(8000, "FPS precisa de permissão", "Feche o Reator e abra com o botão direito, em \"Executar como administrador\".", ToolTipIcon.None);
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

        Olhar();
        float destino = aberto ? 1 : 0;
        bool empurrando = passo != destino;
        if (empurrando)
        {
            passo = semMovimento ? destino : aberto ? Math.Min(1, passo + dt / Voo) : Math.Max(0, passo - dt / Voo);
            abre = Suave(passo);
        }
        bool mexe = empurrando | Ir(ref ajuste, emAjustes && aberto ? 1 : 0, dt, 13) | Ir(ref realce, sobre >= 0 ? 1 : 0, dt, 16)
            | Ir(ref mic, ligado[MIC] && discord.Estado >= 0 ? 1 : 0, dt, 14) | Ir(ref mudo, discord.Estado == 1 ? 1 : 0, dt, 18)
            | Ir(ref some, atravessa ? 1 : 0, dt, 16)
            | Ir(ref larg, alvoW, dt, empurrando ? 45 : 14) | Ir(ref alt, alvoH, dt, 14);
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
        if (!parado || mudou || sobre != sobreAntes || fps != fpsAntes || baterias != bateriasAntes || agora - ultimoDesenho > 5000 || agora < ultimoDesenho)
        {
            Desenhar();
            Mostrar();
            sobreAntes = sobre; fpsAntes = fps; bateriasAntes = baterias; ultimoDesenho = agora;
        }
        int ritmo = mexe || arrastando ? 15 : atravessa ? 33 : parado ? 250 : telaCheia ? 66 : 33; // em jogo, metade dos quadros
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
        if (ligado[FPS] && f >= 0) x = Juntar(l, x, "FPS", f.ToString(), Texto);
        for (int i = 0; i < 3; i++)
            if (ligado[i]) x = Juntar(l, x, Curtos[i], Pct(valor[i]), Calor(i) >= 1 ? Cor(Calor(i)) : Texto);
        foreach (int item in LinhasDeBateria())
        {
            var b = bs[item - TECLADO];
            Color c = (DateTime.Now - b.Quando).TotalMinutes > 12 ? Apagado
                    : b.Carregando ? Azul : b.Nivel <= 20 ? Vermelho : b.Nivel <= 35 ? Ambar : Texto;
            x = Juntar(l, x, Nomes[item], b.Nivel + "%", c);
        }
        return x;
    }

    float Inicio() { return Alt + 1 + 17 * mic; }

    float Juntar(List<Trecho> l, float x, string nome, string val, Color cor)
    {
        float n = Medida(nome, fMiudo) + 4;
        // largura mínima de dois dígitos, para a faixa não tremer a cada leitura
        float w = n + Math.Max(Medida(val, fValor), Medida("00%", fValor));
        l.Add(new Trecho { Nome = nome, Valor = val, Cor = cor, X = x, W = n });
        return x + w + 11;
    }

    float LarguraAlvo(float fimDaLinha)
    {
        if (emAjustes && aberto) return LargAj;
        string n = NumeroDentro();
        float fechada = Inicio() - 1 + (n == null ? 0 : Medida(n, fValor) + 4) + 15;
        return Mix(fechada, fimDaLinha + 30, abre);
    }

    float AlturaAlvo() { return emAjustes && aberto ? Alt + LinhasDeAjuste() * LinhaAj + 15 : Alt; }

    static float Mix(float a, float b, float t) { return a + (b - a) * t; }

    // ---------- desenho ----------
    void Desenhar()
    {
        var linha = new List<Trecho>();
        float fim = Montar(linha);
        alvoW = LarguraAlvo(fim); alvoH = AlturaAlvo();
        if (larg == 0) { larg = alvoW; alt = alvoH; }

        var a = Screen.FromPoint(Point.Round(centro)).WorkingArea;
        float w = larg, h = alt;
        janela = new Rectangle(
            (int)Math.Round(Math.Max(a.Left, Math.Min(centro.X - Alt / 2 * S, a.Right - w * S))),
            (int)Math.Round(Math.Max(a.Top, Math.Min(centro.Y - Alt / 2 * S, a.Bottom - h * S))),
            (int)Math.Ceiling((w + (Jato() > 0 && !aberto ? Rastro : 0)) * S), (int)Math.Ceiling(h * S));

        g.ResetTransform();
        g.ResetClip();
        g.SetClip(new Rectangle(0, 0, janela.Width, janela.Height));
        g.Clear(Color.Transparent);
        g.ScaleTransform(S, S);
        areas.Clear();
        Area(CORPO, 0, 0, w, h);

        using (var c = Caixa(0, 0, w, h, Mix(Alt / 2, 11, ajuste)))
        using (var b = new SolidBrush(Fundo)) g.FillPath(b, c);

        Color cor = CorDaCarga();
        float meio = Alt / 2;
        DesenharNucleo(cor);
        Alerta(meio, meio);

        // o texto só existe até a setinha: a faixa se abre como uma cortina
        var corte = g.Save();
        g.SetClip(new RectangleF(0, 0, w - 14 - (aberto ? 36 * Jato() : 0), h), CombineMode.Intersect);
        float texto = abre * (1 - ajuste);
        if (texto > 0.01f)
            foreach (var t in linha)
            {
                Escrever(t.Nome, fMiudo, Alfa(Apagado, texto), t.X, meio);
                Escrever(t.Valor, fValor, Alfa(t.Cor, texto), t.X + t.W, meio);
            }
        string so = NumeroDentro();
        if (so != null && abre < 1) Escrever(so, fValor, Alfa(Texto, 1 - abre), Inicio(), meio);
        g.Restore(corte);

        if (texto > 0.5f)
        {
            using (var b = new SolidBrush(Alfa(sobre == AJUSTES ? Texto : Apagado, texto * (1 - Jato()))))
                for (int i = 0; i < 3; i++) Disco(b, w - 28 + i * 4, meio, 1.1f);
            Area(AJUSTES, w - 33, 0, 17, Alt);
        }
        if (ajuste > 0.01f) DesenharAjustes(ajuste, w);
        DesenharSeta(w - 9, meio);
        if (Jato() > 0) DesenharJato(aberto ? w - 17 : w + 1, meio, aberto ? 1 : -1, Jato(), cor);
    }

    // ---------- jato ----------
    // Um propulsor empurra a ponta da faixa: por dentro ao abrir, por fora ao fechar.
    const float Rastro = 48, Voo = 1.3f; // Voo = segundos para abrir ou fechar

    float Jato() { return ajuste > 0.01f || emAjustes ? 0 : Math.Min(1, 6 * passo * (1 - passo)); }

    // x = bico, encostado no que ele empurra; lado = para onde voa.
    void DesenharJato(float x, float y, int lado, float f, Color cor)
    {
        var antes = g.Save();
        g.TranslateTransform(x, y);
        g.ScaleTransform(lado, 1);
        float treme = 0.85f + 0.15f * (float)Math.Sin(passo * 90), chama = 34 * f * treme;
        Color claro = Mistura(cor, Color.White, 0.75f);
        Brilho(-9, 0, 10, Alfa(cor, 0.5f * f), Alfa(cor, 0), 0.1f);
        Chama(-9, chama, 3.6f, Alfa(cor, 0.75f * f));
        Chama(-9, chama * 0.55f, 1.9f, Alfa(claro, f));
        // faíscas que ficam para trás
        for (int i = 0; i < 5; i++)
        {
            float t = (passo * 5 + i * 0.37f) % 1;
            if (t < 0) t += 1;
            using (var b = new SolidBrush(Alfa(claro, f * (1 - t) * 0.9f)))
                Disco(b, -12 - 30 * t, (i % 2 == 0 ? 1 : -1) * (1 + (1.2f + i) * t), 0.9f - 0.4f * t);
        }
        using (var b = new SolidBrush(Alfa(claro, f)))
        {
            g.FillPolygon(b, new[] { new PointF(0, 0), new PointF(-5, -2.6f), new PointF(-9.5f, -2), new PointF(-9.5f, 2), new PointF(-5, 2.6f) });
            g.FillPolygon(b, new[] { new PointF(-5, -2), new PointF(-10.5f, -5.6f), new PointF(-9, -1.6f) });
            g.FillPolygon(b, new[] { new PointF(-5, 2), new PointF(-10.5f, 5.6f), new PointF(-9, 1.6f) });
        }
        using (var b = new SolidBrush(Alfa(cor, f))) Disco(b, -5.6f, 0, 1.2f);
        g.Restore(antes);
    }

    void Chama(float x, float tam, float r, Color c)
    {
        if (tam < 1) return;
        using (var b = new LinearGradientBrush(new PointF(x - tam - 1, 0), new PointF(x + 1, 0), Alfa(c, 0), c))
        using (var p = new GraphicsPath())
        {
            p.AddBezier(x, -r, x - tam * 0.3f, -r, x - tam * 0.6f, -r * 0.3f, x - tam, 0);
            p.AddBezier(x - tam, 0, x - tam * 0.6f, r * 0.3f, x - tam * 0.3f, r, x, r);
            p.CloseFigure();
            g.FillPath(b, p);
        }
    }

    // O reator é desenhado quatro vezes maior e reduzido com filtro bom: sai liso mesmo com 20 px.
    const int Lado = 26, Comprido = 46, Fino = 4;
    Bitmap grande;

    void DesenharNucleo(Color cor)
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
            Nucleo(13, 13, RNucleo, cor);
            if (mic > 0.01f) Microfone(33, 13);
        }
        g = fora;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(grande, new RectangleF(0, 0, larguraPx / S, py / S), new RectangleF(0, 0, grande.Width, grande.Height), GraphicsUnit.Pixel);
    }

    // Branco = aberto. Vermelho e riscado = mudo.
    void Microfone(float x, float y)
    {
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
        using (var pen = new Pen(Fundo, 3.4f)) g.DrawLine(pen, de, ate);
        using (var pen = new Pen(c, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, de, ate);
    }

    // Aro de oito bobinas, que acendem com a carga, e um plasma que gira no centro.
    void Nucleo(float cx, float cy, float R, Color cor)
    {
        float carga = (float)Carga(), rb = R * 0.87f;
        Brilho(cx, cy, R * 1.36f, Alfa(cor, 0.28f), Alfa(cor, 0), 0.62f);
        using (var b = new SolidBrush(Color.FromArgb(5, 9, 15))) Disco(b, cx, cy, R);
        using (var pen = new Pen(cor, R * 0.2f))
            for (int k = 0; k < 8; k++)
            {
                pen.Color = Alfa(cor, 0.5f + 0.5f * Math.Max(0, Math.Min(1, carga * 8 - k)));
                g.DrawArc(pen, cx - rb, cy - rb, 2 * rb, 2 * rb, -90 + k * 45 + 6, 33);
            }

        float rn = R * 0.62f;
        using (var limite = new GraphicsPath())
        {
            limite.AddEllipse(cx - rn, cy - rn, 2 * rn, 2 * rn);
            var antes = g.Save();
            g.SetClip(limite, CombineMode.Intersect);
            Brilho(cx, cy, rn * 1.05f, Alfa(cor, 0.85f), Alfa(cor, 0.18f), 0.1f);
            // três focos de luz em órbitas e velocidades diferentes: o desenho nunca fica parado
            Color claro = Mistura(cor, Color.White, 0.7f);
            for (int i = 0; i < 3; i++)
            {
                double t = fase * (i == 1 ? -2 : i + 1) + i * 2.1;
                float d = rn * (0.42f + 0.12f * (float)Math.Sin(fase + i));
                Brilho(cx + d * (float)Math.Cos(t), cy + d * (float)Math.Sin(t), rn * 0.62f, Alfa(claro, 0.8f), Alfa(claro, 0), 0.05f);
            }
            float p = 0.5f + 0.5f * (float)Math.Sin(2 * fase);
            Brilho(cx, cy, rn * (0.62f + 0.14f * p), Color.White, Color.FromArgb(0, 255, 255, 255), 0.25f);
            g.Restore(antes);
        }
    }

    void DesenharAjustes(float a, float w)
    {
        Escrever("Mostrar", fMiudo, Alfa(Apagado, a), Inicio(), Alt / 2);
        var corte = g.Save();
        g.SetClip(new RectangleF(0, Alt, w, Math.Max(0, alt - Alt - 2)), CombineMode.Intersect);
        float y = Alt + 2;
        for (int k = 0; k < Itens + 3; k++)
        {
            int i = k < Itens ? Ordem[k] : k;
            if (!Existe(i)) continue;
            if (i == Itens)
            {
                using (var pen = new Pen(Alfa(Apagado, a * 0.25f))) g.DrawLine(pen, 10, y + 4, w - 10, y + 4);
                y += 8;
            }
            int id = i < Itens ? i : i == Itens ? ANIMAR : i == Itens + 1 ? INICIAR : SAIR;
            if (sobre == id && emAjustes)
                using (var c = Caixa(4, y, w - 8, LinhaAj, 6))
                using (var b = new SolidBrush(Alfa(Color.White, a * 0.07f * realce))) g.FillPath(b, c);
            float m = y + LinhaAj / 2;
            Escrever(i < Itens ? Nomes[i] : i == Itens ? "Animações" : i == Itens + 1 ? "Abrir com o Windows" : "Fechar o Reator", fTexto, Alfa(Texto, a * 0.92f), 10, m);
            if (i < chave.Length) Interruptor(w - 34, m, chave[i], a);
            if (emAjustes) Area(id, 4, y, w - 8, LinhaAj);
            y += LinhaAj;
        }
        g.Restore(corte);
    }

    // Aponta para fora quando recolhida, para dentro quando aberta e para cima nos ajustes.
    void DesenharSeta(float x, float y)
    {
        double ang = Math.PI * (abre + 0.5 * ajuste);
        float cs = (float)Math.Cos(ang), sn = (float)Math.Sin(ang);
        Func<float, float, PointF> gira = delegate(float px, float py) { return new PointF(x + px * cs - py * sn, y + px * sn + py * cs); };
        using (var pen = new Pen(sobre == SETA ? Texto : Apagado, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(pen, new[] { gira(-1.4f, -2.8f), gira(1.4f, 0), gira(-1.4f, 2.8f) });
        Area(SETA, x - 7, 0, 16, Alt);
    }

    // Ponto âmbar no reator recolhido quando algum aparelho está com pouca bateria.
    void Alerta(float cx, float cy)
    {
        if (abre > 0.5f) return;
        foreach (int i in LinhasDeBateria())
        {
            var b = baterias[i - TECLADO];
            if (!b.Presente || b.Nivel < 0 || b.Nivel > 20 || b.Carregando) continue;
            using (var f = new SolidBrush(Alfa(Fundo, 1 - abre * 2))) Disco(f, cx + 6.5f, cy - 6.5f, 3.6f);
            using (var f = new SolidBrush(Alfa(Ambar, 1 - abre * 2))) Disco(f, cx + 6.5f, cy - 6.5f, 2.4f);
            return;
        }
    }

    // ---------- peças ----------
    void Interruptor(float x, float y, float t, float a)
    {
        using (var c = Caixa(x, y - 6.5f, 24, 13, 6.5f))
        using (var b = new SolidBrush(Alfa(Mistura(Color.FromArgb(44, 56, 69), Azul, t), a))) g.FillPath(b, c);
        using (var b = new SolidBrush(Alfa(Mistura(Color.FromArgb(170, 184, 198), Fundo, t), a))) Disco(b, x + 6.5f + 11 * t, y, 4.3f);
    }

    void Brilho(float x, float y, float r, Color dentro, Color fora, float cheio)
    {
        using (var p = new GraphicsPath())
        {
            p.AddEllipse(x - r, y - r, 2 * r, 2 * r);
            using (var b = new PathGradientBrush(p) { CenterPoint = new PointF(x, y), CenterColor = dentro, SurroundColors = new[] { fora }, FocusScales = new PointF(cheio, cheio) })
                g.FillPath(b, p);
        }
    }

    void Disco(Brush b, float x, float y, float r) { g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r); }
    void Aro(Pen p, float x, float y, float r) { g.DrawEllipse(p, x - r, y - r, 2 * r, 2 * r); }
    // Encaixa o texto no pixel inteiro; fora dele as letras borram.
    void Escrever(string s, Font f, Color c, float x, float y)
    {
        using (var b = new SolidBrush(c))
            g.DrawString(s, f, b, (float)Math.Round(x * S) / S, (float)Math.Round((y - f.GetHeight(96) / 2) * S) / S, Tipo);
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
    static float Suave(float t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }
    static readonly CultureInfo Br = new CultureInfo("pt-BR");
    static string Pct(double v) { return (int)Math.Round(v * 100) + "%"; }

    // ---------- carga e cor ----------
    // As bobinas seguem o mais ocupado entre CPU e GPU; a memória só conta se for a única medida ligada.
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

    static Color Cor(double calor) { return calor <= 1 ? Mistura(Azul, Ambar, (float)calor) : Mistura(Ambar, Vermelho, (float)calor - 1); }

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
        float x = p.X / S, y = p.Y / S; int achou = -1;
        foreach (var a in areas) if (a.Value.Contains(x, y) && (achou < 0 || achou == CORPO)) achou = a.Key;
        return achou;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        apertado = true; arrastando = false;
        inicioMouse = Cursor.Position;
        // arrasta a partir de onde a faixa está de fato, já que a borda da tela pode tê-la empurrado
        inicioCentro = new PointF(janela.X + Alt / 2 * S, janela.Y + Alt / 2 * S);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (apertado)
        {
            Point m = Cursor.Position; int dx = m.X - inicioMouse.X, dy = m.Y - inicioMouse.Y;
            if (!arrastando && dx * dx + dy * dy > 25) { arrastando = true; Acordar(); }
            if (arrastando) centro = Prender(new PointF(inicioCentro.X + dx, inicioCentro.Y + dy));
            return;
        }
        Olhar();
    }

    // Com o mouse em cima, a faixa fica quase transparente e o clique vai para o que está atrás dela.
    // Só a setinha e os três pontinhos continuam clicáveis. Nos ajustes, o painel todo funciona normalmente.
    bool atravessa, clicou;
    Point ondeClicou;

    void Olhar()
    {
        if (apertado) return;
        Point m = Rato;
        int id = Achar(new Point(m.X - janela.X, m.Y - janela.Y));
        // depois de um clique, continua visível até o mouse andar um pouco: dá tempo de ler o que abriu
        if (id < 0 || Math.Abs(m.X - ondeClicou.X) + Math.Abs(m.Y - ondeClicou.Y) > 12 * S) clicou = false;
        bool passa = id == CORPO && !clicou && !emAjustes && ajuste < 0.01f && passo == (aberto ? 1 : 0);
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
        }
        centro = Prender(centro);
    }

    void Salvar()
    {
        var l = new List<string> { "x=" + (int)centro.X, "y=" + (int)centro.Y, "aberto=" + (aberto ? 1 : 0), "animar=" + (semMovimento ? 0 : 1) };
        for (int i = 0; i < Itens; i++) l.Add(Chaves[i] + "=" + (ligado[i] ? 1 : 0));
        try { File.WriteAllLines(Arquivo, l.ToArray()); }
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
        IntPtr bits;
        dc = CreateCompatibleDC(IntPtr.Zero);
        dib = CreateDIBSection(dc, ref i, 0, out bits, IntPtr.Zero, 0);
        SelectObject(dc, dib);
        tela = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
        g = Graphics.FromImage(tela);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    }

    void Mostrar()
    {
        g.Flush(FlushIntention.Sync);
        var pos = new Par(janela.X, janela.Y); var tam = new Par(janela.Width, janela.Height); var zero = new Par(0, 0);
        int mistura = 0x01000000 | (int)(255 * (1 - 0.82f * some)) << 16; // transparência de cada pixel, vezes a da faixa toda
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref tam, dc, ref zero, 0, ref mistura, 2);
    }

    [StructLayout(LayoutKind.Sequential)] struct Canto { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Canto c);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);

    // Só conta se for no monitor em que o Reator está.
    bool TelaCheia()
    {
        IntPtr h = GetForegroundWindow(); Canto c;
        if (h == IntPtr.Zero || !GetWindowRect(h, out c)) return false;
        if ((GetWindowLong(h, -16) & 0xC00000) == 0xC00000) return false;    // tem barra de título: é só uma janela maximizada
        var classe = new System.Text.StringBuilder(32); GetClassName(h, classe, 32);
        if (classe.ToString() == "Progman" || classe.ToString() == "WorkerW") return false; // área de trabalho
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
        valor[CPU] = 1;
        Nucleo(13, 13, 9.5f, Azul);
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
            r.valor[0] = c; r.valor[1] = gp; r.valor[2] = m; r.larg = 0; r.mic = 1; r.mudo = nome[0] % 2; r.passo = ab; r.abre = Suave(ab); r.ajuste = aj; r.aberto = ab > 0.5f; r.emAjustes = aj > 0.5f; r.fase = 1.2;
            for (int i = 0; i < r.chave.Length; i++) r.chave[i] = r.Marcado(i) ? 1 : 0;
            r.Desenhar(); r.g.Flush(FlushIntention.Sync);
            using (var b = new Bitmap(r.janela.Width + 24, r.janela.Height + 24))
            using (var gg = Graphics.FromImage(b))
            {
                gg.Clear(Color.FromArgb(96, 104, 112));
                gg.DrawImage(r.tela, new Rectangle(12, 12, r.janela.Width, r.janela.Height), new Rectangle(0, 0, r.janela.Width, r.janela.Height), GraphicsUnit.Pixel);
                b.Save(Path.Combine(pasta, nome + ".png"), ImageFormat.Png);
            }
        };
        r.baterias[0] = new Bateria { Presente = true, Nivel = 98, Quando = DateTime.Now };
        r.ligado[FPS] = true; r.fps = 196;
        foto("1-fechado", .32, .14, .48, 0, 0);
        foto("2-meio", .32, .14, .48, .5f, 0);
        foto("2-meio-abrindo", .32, .14, .48, .55f, 0);
        foto("3-aberto", .32, .14, .48, 1, 0);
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
