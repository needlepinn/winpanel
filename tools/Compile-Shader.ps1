# Compiles the shaders with the compiler that ships with Windows.
$ErrorActionPreference = 'Stop'
$folder = Join-Path $PSScriptRoot '..\src\WinPanel\Appearance' | Resolve-Path

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class ShaderCompiler
{
    [DllImport("d3dcompiler_47.dll")]
    static extern int D3DCompile(byte[] source, IntPtr length, string name, IntPtr defines, IntPtr include,
        string entry, string target, int flags1, int flags2, out IntPtr code, out IntPtr errors);
    delegate IntPtr GetPointer(IntPtr self);
    static byte[] Read(IntPtr blob)
    {
        IntPtr table = Marshal.ReadIntPtr(blob);
        var data = Marshal.GetDelegateForFunctionPointer<GetPointer>(Marshal.ReadIntPtr(table, 3 * IntPtr.Size))(blob);
        var size = Marshal.GetDelegateForFunctionPointer<GetPointer>(Marshal.ReadIntPtr(table, 4 * IntPtr.Size))(blob);
        var bytes = new byte[(int)size];
        Marshal.Copy(data, bytes, 0, bytes.Length);
        Marshal.Release(blob);
        return bytes;
    }
    public static byte[] Compile(byte[] source, string name)
    {
        const int optimize = 1 << 15;
        IntPtr code, errors;
        int result = D3DCompile(source, (IntPtr)source.Length, name, IntPtr.Zero, IntPtr.Zero, "main", "ps_3_0", optimize, 0, out code, out errors);
        string text = errors == IntPtr.Zero ? "" : System.Text.Encoding.ASCII.GetString(Read(errors));
        if (result < 0) throw new Exception(text);
        return Read(code);
    }
}
"@

foreach ($name in 'LiquidGlass', 'Genie') {
    $code = [ShaderCompiler]::Compile([IO.File]::ReadAllBytes("$folder\$name.hlsl"), "$name.hlsl")
    [IO.File]::WriteAllBytes("$folder\$name.ps", $code)
    "$name.ps: $($code.Length) bytes"
}
