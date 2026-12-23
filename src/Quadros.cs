using System;
using System.Runtime.InteropServices;

// FPS do jogo em tela cheia, contado pelo driver da AMD (biblioteca ADLX, que vem com ele).
// Só pergunta ao driver: não abre, não altera e não injeta nada no jogo.
class Quadros
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string nome, IntPtr zero, uint modo);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr dll, string nome);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int VersaoFn(out ulong v);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int IniciarFn(ulong v, out IntPtr sistema);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ObterFn(IntPtr eu, out IntPtr objeto);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int NumeroFn(IntPtr eu, out int valor);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SoltarFn(IntPtr eu);

    IntPtr medidas;
    ObterFn fpsAtual;
    bool tentou;

    public bool Disponivel { get { if (!tentou) { tentou = true; Iniciar(); } return fpsAtual != null; } }

    // Os objetos da ADLX são tabelas de funções; a posição de cada uma vem dos cabeçalhos públicos da AMD.
    static T Funcao<T>(IntPtr objeto, int posicao)
    {
        return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(objeto), posicao * IntPtr.Size), typeof(T));
    }

    void Iniciar()
    {
        IntPtr dll = LoadLibraryEx("amdadlx64.dll", IntPtr.Zero, 0x800); // só a cópia do sistema
        if (dll == IntPtr.Zero) return;                                  // não é AMD
        IntPtr pv = GetProcAddress(dll, "ADLXQueryFullVersion"), pi = GetProcAddress(dll, "ADLXInitialize");
        if (pv == IntPtr.Zero || pi == IntPtr.Zero) return;
        ulong v; IntPtr sistema, m;
        if (((VersaoFn)Marshal.GetDelegateForFunctionPointer(pv, typeof(VersaoFn)))(out v) != 0) return;
        if (((IniciarFn)Marshal.GetDelegateForFunctionPointer(pi, typeof(IniciarFn)))(v, out sistema) > 2 || sistema == IntPtr.Zero) return;
        if (Funcao<ObterFn>(sistema, 9)(sistema, out m) != 0 || m == IntPtr.Zero) return;
        medidas = m;
        fpsAtual = Funcao<ObterFn>(m, 20);
    }

    // -1 = nenhum jogo sendo medido.
    public int Ler()
    {
        IntPtr r; int fps;
        if (!Disponivel || fpsAtual(medidas, out r) != 0 || r == IntPtr.Zero) return -1;
        int erro = Funcao<NumeroFn>(r, 4)(r, out fps);
        Funcao<SoltarFn>(r, 1)(r);
        return erro == 0 && fps > 0 && fps < 5000 ? fps : -1;
    }
}
