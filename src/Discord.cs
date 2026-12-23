using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Lê, pela acessibilidade do Windows, se o botão "Silenciar" do Discord está ligado.
// Só observa: não clica, não usa a conta e não fala com os servidores do Discord.
class Discord
{
    public volatile int Estado = -1; // -1 = não sei, 0 = microfone aberto, 1 = mudo

    const int IdAutomacao = 30011, EstadoDoBotao = 30086, Descendentes = 4;

    IAutomacao uia;
    IElemento mudo, surdo;
    IntPtr janelaDiscord;

    // Devolve quanto esperar, em ms, até a próxima leitura.
    public int Ler()
    {
        try
        {
            if (mudo == null && !Procurar()) { Estado = -1; return 3000; }
            // Coberto por um jogo, o Discord para de atualizar o que informa. Pedir que a janela se redesenhe
            // (o mesmo que o Windows faz quando ela reaparece) traz o estado certo para a próxima leitura.
            RedrawWindow(janelaDiscord, IntPtr.Zero, IntPtr.Zero, 1);
            int m = Botao(mudo), s = surdo == null ? 0 : Botao(surdo);
            if (m < 0) throw new COMException();
            Estado = m == 1 || s == 1 ? 1 : 0; // sem áudio também corta o microfone
            return 300;
        }
        catch (Exception e) // o Discord fechou ou redesenhou a tela: melhor "não sei" do que um estado velho
        {
            if (!(e is COMException || e is InvalidCastException || e is InvalidOperationException || e is ArgumentException)) throw;
            mudo = surdo = null; Estado = -1;
            return 1000;
        }
    }

    public void Parar() { mudo = surdo = null; Estado = -1; }

    static int Botao(IElemento e)
    {
        object v; e.GetCurrentPropertyValue(EstadoDoBotao, out v);
        return v is int && (int)v <= 1 ? (int)v : -1;
    }

    bool Procurar()
    {
        var pids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName("Discord")) { pids.Add((uint)p.Id); p.Dispose(); }
        if (pids.Count == 0) return false;
        if (uia == null) uia = (IAutomacao)new CUIAutomation();
        ICondicao cMudo, cSurdo;
        uia.CreatePropertyCondition(IdAutomacao, "user-panel-mute", out cMudo);
        uia.CreatePropertyCondition(IdAutomacao, "user-panel-deafen", out cSurdo);

        // também vale com a janela escondida na bandeja
        for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, null, null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, null, null))
        {
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (!pids.Contains(pid) || GetWindowTextLength(h) == 0) continue;
            IElemento janela; uia.ElementFromHandle(h, out janela);
            if (janela == null) continue;
            janela.FindFirst(Descendentes, cMudo, out mudo);
            if (mudo == null) continue;
            janelaDiscord = h;
            janela.FindFirst(Descendentes, cSurdo, out surdo);
            return true;
        }
        return false;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr pai, IntPtr depois, string classe, string titulo);
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr area, IntPtr regiao, int modo);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr h);

    // Só os métodos usados têm assinatura real; os "_" guardam a posição dos outros na tabela COM.
    [ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")] class CUIAutomation { }
    [ComImport, Guid("352ffba8-0973-437c-a61f-f64cafd81df9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ICondicao { }

    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAutomacao
    {
        void _1(); void _2(); void _3();
        void ElementFromHandle(IntPtr h, out IElemento e);
        void _5(); void _6(); void _7(); void _8(); void _9(); void _10(); void _11(); void _12();
        void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19(); void _20();
        void CreatePropertyCondition(int id, [MarshalAs(UnmanagedType.Struct)] object valor, out ICondicao c);
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IElemento
    {
        void _1(); void _2();
        void FindFirst(int escopo, ICondicao c, out IElemento e);
        void _4(); void _5(); void _6(); void _7();
        void GetCurrentPropertyValue(int id, [MarshalAs(UnmanagedType.Struct)] out object v);
    }
}
