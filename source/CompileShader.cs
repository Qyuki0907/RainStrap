using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal static class CompileShader
{
    [ComImport, Guid("8BA5FB08-5195-40E2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface Blob
    {
        [PreserveSig] IntPtr GetBufferPointer();
        [PreserveSig] IntPtr GetBufferSize();
    }
    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi, CallingConvention = CallingConvention.StdCall)]
    private static extern int D3DCompile(byte[] source, IntPtr length, string name, IntPtr defines, IntPtr include,
        string entry, string target, uint flags, uint effectFlags, out Blob code, out Blob errors);

    private static int Main(string[] args)
    {
        Blob code = null, errors = null;
        try {
            byte[] source = Encoding.UTF8.GetBytes(File.ReadAllText(args[0]));
            int result = D3DCompile(source, new IntPtr(source.Length), args[0], IntPtr.Zero, IntPtr.Zero, "main", "ps_2_0", 1 << 15, 0, out code, out errors);
            if (result < 0) throw new InvalidOperationException(errors == null ? "Shader compilation failed." : Marshal.PtrToStringAnsi(errors.GetBufferPointer()));
            byte[] output = new byte[code.GetBufferSize().ToInt32()]; Marshal.Copy(code.GetBufferPointer(), output, 0, output.Length); File.WriteAllBytes(args[1], output); return 0;
        }
        catch (Exception exception) { Console.Error.WriteLine(exception.Message); return 1; }
        finally { if (code != null) Marshal.ReleaseComObject(code); if (errors != null) Marshal.ReleaseComObject(errors); }
    }
}
