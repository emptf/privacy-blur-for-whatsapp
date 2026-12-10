using System.Net;
using System.Runtime.InteropServices;
using WhatsAppPrivacyBlur.Core.Native;

namespace WhatsAppPrivacyBlur.Core;

public sealed record TcpListener(IPAddress Address, int Port, int OwnerPid)
{
    public bool IsLoopback => IPAddress.IsLoopback(Address);
}

/// <summary>Lista listeners TCP (IPv4/IPv6) com o PID dono, sem abrir conexões.</summary>
public static class PortProbe
{
    public static IReadOnlyList<TcpListener> GetListeners(int port) =>
        GetAllListeners().Where(l => l.Port == port).ToList();

    public static List<TcpListener> GetAllListeners()
    {
        var list = new List<TcpListener>();
        ReadTable(NativeMethods.AF_INET, rowSize: 24, list, (buf, off) =>
        {
            var addr = new IPAddress(BitConverter.ToUInt32(buf, off + 4));
            var port = NetPort(BitConverter.ToUInt32(buf, off + 8));
            var pid = (int)BitConverter.ToUInt32(buf, off + 20);
            return new TcpListener(addr, port, pid);
        });
        ReadTable(NativeMethods.AF_INET6, rowSize: 56, list, (buf, off) =>
        {
            var bytes = new byte[16];
            Array.Copy(buf, off, bytes, 0, 16);
            var scope = BitConverter.ToUInt32(buf, off + 16);
            var port = NetPort(BitConverter.ToUInt32(buf, off + 20));
            var pid = (int)BitConverter.ToUInt32(buf, off + 52);
            return new TcpListener(new IPAddress(bytes, scope), port, pid);
        });
        return list;
    }

    private static int NetPort(uint raw) => (int)(((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF));

    private static void ReadTable(int af, int rowSize, List<TcpListener> output, Func<byte[], int, TcpListener> parse)
    {
        int size = 0;
        NativeMethods.GetExtendedTcpTable(IntPtr.Zero, ref size, false, af, NativeMethods.TCP_TABLE_OWNER_PID_LISTENER, 0);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var ptr = Marshal.AllocHGlobal(size);
            try
            {
                var rc = NativeMethods.GetExtendedTcpTable(ptr, ref size, false, af, NativeMethods.TCP_TABLE_OWNER_PID_LISTENER, 0);
                if (rc == NativeMethods.ERROR_INSUFFICIENT_BUFFER) continue;
                if (rc != 0) throw new System.ComponentModel.Win32Exception((int)rc);

                var buf = new byte[size];
                Marshal.Copy(ptr, buf, 0, size);
                var count = BitConverter.ToUInt32(buf, 0);
                for (int i = 0; i < count; i++)
                    output.Add(parse(buf, 4 + i * rowSize));
                return;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
    }
}
