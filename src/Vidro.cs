using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// O vidro fosco: lê o pedaço da tela atrás do Reator, desfoca e acompanha o fundo:
// claro sobre tela clara, escuro sobre tela escura.
// Usa a API da Lupa do Windows, que deixa a própria janela de fora da leitura e funciona mesmo com os
// "efeitos de transparência" desligados. A imagem fica só na memória e é trocada a cada leitura.
class Vidro
{
    public class Placa : IDisposable
    {
        public Bitmap Imagem;
        public Rectangle Onde;           // em pixels da tela
        public float Claro;              // 0 = vidro escuro, letra branca; 1 = vidro claro, letra escura
        public void Dispose() { Imagem.Dispose(); }
    }

    readonly IntPtr dona;
    readonly int raio, margem;
    readonly object trava = new object();
    readonly AutoResetEvent acorda = new AutoResetEvent(false);
    Rectangle pedido;
    Placa nova;
    Receber recebe;                      // guardado aqui para o coletor de lixo não levar embora
    int[] lido = new int[0], antes = new int[0];
    int lw, lh;
    Rectangle parte;                     // o pedaço que interessa, dentro do que a lupa lê
    bool chegou;

    public volatile bool Mexendo;        // algo muda atrás do vidro
    public volatile bool Falhou;

    public Vidro(IntPtr janela, float escala)
    {
        dona = janela; raio = Raio(escala); margem = 2 * raio;
        new Thread(Cuidar) { IsBackground = true, Name = "vidro" }.Start();
    }

    static int Raio(float escala) { return Math.Max(2, (int)Math.Round(4 * escala)); }

    // Vazio = pausa (em tela cheia, para não pesar no jogo).
    public void Pedir(Rectangle r)
    {
        lock (trava)
        {
            if (r == pedido) return;
            pedido = r;
        }
        acorda.Set();
    }

    // Devolve a imagem nova, se houver. Quem recebe descarta.
    public Placa Pegar() { return Interlocked.Exchange(ref nova, null); }

    void Cuidar()
    {
        try
        {
            if (!MagInitialize()) { Falhou = true; return; }
            IntPtr casa = CreateWindowEx(0x80000, "Static", "", unchecked((int)0x80000000), 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            IntPtr lupa = IntPtr.Zero;
            Size tamanho = Size.Empty;   // o da lupa atual
            recebe = Guardar;

            Rectangle ultimo = Rectangle.Empty;
            int quietas = 0, erros = 0;
            bool jaLeu = false;
            float claro = -1;            // -1 = ainda não olhou
            bool querClaro = false;
            int[] borrado = null;
            for (; ; )
            {
                Application.DoEvents();
                Rectangle r;
                lock (trava) r = pedido;
                if (r.IsEmpty) { Mexendo = false; ultimo = r; claro = -1; acorda.WaitOne(1000); continue; }

                r.Inflate(margem, margem); // o desfoque da beirada precisa do que está em volta
                r.Intersect(Screen.FromRectangle(r).Bounds);
                if (r.Width < 1 || r.Height < 1) { acorda.WaitOne(200); continue; }

                chegou = false;
                // Nunca redimensione a lupa: ao crescer, o Windows copia além da imagem antiga e derruba o programa.
                // Criar outra é seguro, mas caro: ela tem folga, e só é trocada se a faixa não couber ou, já parada, se sobrar demais.
                Rectangle tela = Screen.FromRectangle(r).Bounds;
                var justo = new Size(Math.Min(tela.Width, Degrau(r.Width, 128)), Math.Min(tela.Height, Degrau(r.Height, 64)));
                bool cabe = r.Width <= tamanho.Width && r.Height <= tamanho.Height && tamanho.Width <= tela.Width && tamanho.Height <= tela.Height;
                if (!cabe || quietas > 8 && tamanho != justo)
                {
                    if (!cabe && !tamanho.IsEmpty) // crescendo: dobra, para não trocar de novo no próximo quadro
                    {
                        if (r.Width > tamanho.Width) justo.Width = Math.Min(tela.Width, Math.Max(justo.Width, 2 * tamanho.Width));
                        if (r.Height > tamanho.Height) justo.Height = Math.Min(tela.Height, Math.Max(justo.Height, 2 * tamanho.Height));
                    }
                    if (lupa != IntPtr.Zero) DestroyWindow(lupa);
                    lupa = CreateWindowEx(0, "Magnifier", "", 0x50000000, 0, 0, justo.Width, justo.Height, casa, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                    bool pronta = lupa != IntPtr.Zero && MagSetImageScalingCallback(lupa, recebe) && MagSetWindowFilterList(lupa, 0, 1, new[] { dona });
                    tamanho = pronta ? justo : Size.Empty;
                }
                // lê o tamanho da lupa, sem sair do monitor, e guarda só o pedaço pedido
                int ox = Math.Min(r.Left, tela.Right - tamanho.Width), oy = Math.Min(r.Top, tela.Bottom - tamanho.Height);
                parte = new Rectangle(r.Left - ox, r.Top - oy, r.Width, r.Height);
                bool leu = !tamanho.IsEmpty && MagSetWindowSource(lupa, new Canto { L = ox, T = oy, R = ox + tamanho.Width, B = oy + tamanho.Height }) && chegou;
                if (!leu)
                {
                    Mexendo = false;
                    // se já funcionou, é passageiro (PC bloqueado, por exemplo): continua tentando
                    if (!jaLeu && ++erros > 20) { Falhou = true; return; }
                    Thread.Sleep(jaLeu ? 1000 : 250); continue;
                }
                jaLeu = true;

                bool mudou = r != ultimo || !Iguais();
                if (mudou)
                {
                    ultimo = r;
                    var t = antes; antes = lido; lido = t;
                    borrado = Desfocar(antes, lw, lh, raio);
                    querClaro = EhClaro(borrado, querClaro);
                }
                float destino = querClaro ? 1 : 0;
                if (mudou || claro != destino)
                {
                    quietas = 0; Mexendo = true;
                    claro = claro < 0 ? destino : destino > claro ? Math.Min(1, claro + 0.17f) : Math.Max(0, claro - 0.17f);
                    var p = Interlocked.Exchange(ref nova, new Placa { Imagem = Tingir(borrado, lw, lh, claro), Onde = r, Claro = claro });
                    if (p != null) p.Dispose();
                }
                else if (++quietas > 8) Mexendo = false;
                acorda.WaitOne(quietas > 8 ? 120 : 33); // parado, olha só de vez em quando
            }
        }
        catch (DllNotFoundException) { Falhou = true; }
        catch (EntryPointNotFoundException) { Falhou = true; }
    }

    static int Degrau(int v, int passo) { return (v + passo - 1) / passo * passo; }

    bool Guardar(IntPtr h, IntPtr origem, Cabecalho c, IntPtr destino, Cabecalho cd, Canto a, Canto b, IntPtr regiao)
    {
        if (parte.Right > c.W || parte.Bottom > c.H) return true; // veio menor que o pedido: "chegou" continua falso
        lw = parte.Width; lh = parte.Height;
        if (lido.Length != lw * lh) lido = new int[lw * lh];
        for (int y = 0; y < lh; y++) Marshal.Copy(new IntPtr(origem.ToInt64() + c.Inicio + (long)(y + parte.Y) * c.Passo + parte.X * 4L), lido, y * lw, lw);
        chegou = true;
        return true;
    }

    bool Iguais()
    {
        if (antes.Length != lido.Length) return false;
        for (int i = 0; i < lido.Length; i++) if (lido[i] != antes[i]) return false;
        return true;
    }

    // ---------- desfoque ----------
#if FOTO
    public static Placa Exemplo(int[] p, int w, int h, Rectangle onde)
    {
        var b = Desfocar(p, w, h, Raio(1));
        float claro = EhClaro(b, false) ? 1 : 0;
        return new Placa { Imagem = Tingir(b, w, h, claro), Onde = onde, Claro = claro };
    }
#endif

    static int[] Desfocar(int[] p, int w, int h, int raio)
    {
        var a = new int[p.Length]; var b = new int[p.Length];
        // cada passada desfoca as linhas e vira a imagem; duas viradas desfocam os dois lados
        Passar(p, a, w, h, raio); Passar(a, b, h, w, raio);
        Passar(b, a, w, h, raio); Passar(a, b, h, w, raio);
        return b;
    }

    static int Luz(int c) { return (77 * (c >> 16 & 255) + 151 * (c >> 8 & 255) + 28 * (c & 255)) >> 8; }

    // Com folga entre ir e voltar, para não ficar piscando em um fundo no meio-termo.
    static bool EhClaro(int[] p, bool era)
    {
        long soma = 0;
        foreach (int c in p) soma += Luz(c);
        return soma / p.Length > (era ? 85 : 105);
    }

    // A cor de trás passa, mas a luz fica em uma faixa em que a letra sempre se lê,
    // mesmo com metade da faixa sobre uma janela branca e metade sobre uma preta.
    static Bitmap Tingir(int[] p, int w, int h, float claro)
    {
        var luzes = new int[256];
        for (int i = 0; i < 256; i++)
        {
            float escuro = i < 80 ? 24 + i * 0.85f : 92 + (i - 80) * 0.12f, clara = 255 - (255 - i) * 0.42f;
            luzes[i] = (int)(escuro + (clara - escuro) * claro);
        }
        int forca = (int)(210 - 20 * claro);
        var b = new int[p.Length];
        for (int i = 0; i < b.Length; i++)
        {
            int c = p[i], luz = Luz(c), nova = luzes[luz];
            b[i] = unchecked((int)0xFF000000) | Tom(c >> 16 & 255, luz, nova, forca) << 16 | Tom(c >> 8 & 255, luz, nova, forca) << 8 | Tom(c & 255, luz, nova, forca);
        }
        var m = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        var d = m.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(b, 0, d.Scan0, b.Length);
        m.UnlockBits(d);
        return m;
    }

    static int Tom(int v, int luz, int nova, int forca) { return Math.Max(0, Math.Min(255, nova + (v - luz) * forca / 256)); }

    static void Passar(int[] de, int[] para, int w, int h, int raio)
    {
        int n = 2 * raio + 1;
        for (int y = 0; y < h; y++)
        {
            int l = y * w, r = 0, g = 0, b = 0;
            for (int k = -raio; k <= raio; k++)
            {
                int c = de[l + Math.Max(0, Math.Min(w - 1, k))];
                r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255;
            }
            for (int x = 0; x < w; x++)
            {
                para[x * h + y] = r / n << 16 | g / n << 8 | b / n;
                int sai = de[l + Math.Max(0, x - raio)], entra = de[l + Math.Min(w - 1, x + raio + 1)];
                r += (entra >> 16 & 255) - (sai >> 16 & 255); g += (entra >> 8 & 255) - (sai >> 8 & 255); b += (entra & 255) - (sai & 255);
            }
        }
    }

    // ---------- Windows ----------
    [StructLayout(LayoutKind.Sequential)] struct Canto { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct Cabecalho { public uint W, H; public Guid Formato; public uint Passo, Inicio; public UIntPtr Tamanho; }
    delegate bool Receber(IntPtr h, IntPtr origem, Cabecalho c, IntPtr destino, Cabecalho cd, Canto a, Canto b, IntPtr regiao);
    [DllImport("Magnification.dll")] static extern bool MagInitialize();
    [DllImport("Magnification.dll")] static extern bool MagSetImageScalingCallback(IntPtr h, Receber c);
    [DllImport("Magnification.dll")] static extern bool MagSetWindowSource(IntPtr h, Canto r);
    [DllImport("Magnification.dll")] static extern bool MagSetWindowFilterList(IntPtr h, int modo, int n, IntPtr[] l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string classe, string t, int estilo, int x, int y, int w, int h, IntPtr pai, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
}
