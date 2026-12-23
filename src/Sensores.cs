using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// CPU, GPU e memória. Chamado sempre pela mesma thread.
class Medidor
{
    [StructLayout(LayoutKind.Sequential)]
    struct MemStatus { public uint Len, Load; public ulong Total, Avail, TotalPage, AvailPage, TotalVirt, AvailVirt, Ext; }

    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus m);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(string src, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint fmt, ref uint size, ref uint count, IntPtr items);

    long idle0, total0;
    IntPtr query, counter, buf;
    uint bufSize;
    readonly Dictionary<string, double> motores = new Dictionary<string, double>();

    public double Cpu, Gpu, Mem;

    public void Ler(bool comGpu)
    {
        long idle, kernel, user;
        if (GetSystemTimes(out idle, out kernel, out user))
        {
            long total = kernel + user; // kernel já inclui o tempo ocioso
            if (total0 != 0 && total > total0) Cpu = Limitar(1 - (double)(idle - idle0) / (total - total0));
            idle0 = idle; total0 = total;
        }
        var m = new MemStatus(); m.Len = (uint)Marshal.SizeOf(typeof(MemStatus));
        if (GlobalMemoryStatusEx(ref m) && m.Total > 0)
            Mem = (double)(m.Total - m.Avail) / m.Total;
        if (comGpu) Gpu = LerGpu();
    }

    // Mesma conta do Gerenciador de Tarefas: soma os processos em cada motor da placa e pega o motor mais ocupado.
    double LerGpu()
    {
        if (query == IntPtr.Zero)
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) return 0;
            PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out counter);
        }
        if (counter == IntPtr.Zero || PdhCollectQueryData(query) != 0) return 0;

        const uint Double = 0x200, MoreData = 0x800007D2;
        uint size = bufSize, count = 0;
        uint r = PdhGetFormattedCounterArrayW(counter, Double, ref size, ref count, buf);
        if (r == MoreData)
        {
            if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
            bufSize = size + size / 4; buf = Marshal.AllocHGlobal((int)bufSize);
            size = bufSize;
            r = PdhGetFormattedCounterArrayW(counter, Double, ref size, ref count, buf);
        }
        if (r != 0) return 0;

        motores.Clear();
        double max = 0;
        for (int i = 0; i < count; i++)
        {
            IntPtr item = new IntPtr(buf.ToInt64() + i * 24L); // nome (8), status (4+4), valor (8)
            if (Marshal.ReadInt32(item, 8) > 1) continue;
            double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
            if (v <= 0) continue;
            string nome = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
            int p = nome.IndexOf("luid", StringComparison.Ordinal);
            string motor = p < 0 ? nome : nome.Substring(p);
            double soma; motores.TryGetValue(motor, out soma);
            motores[motor] = soma += v;
            if (soma > max) max = soma;
        }
        return Limitar(max / 100);
    }

    static double Limitar(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
}
