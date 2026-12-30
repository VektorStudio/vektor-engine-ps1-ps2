using System;
using System.IO;
using Ps1Engine.Core.Common;

namespace Ps1Engine.EntradaPs1Lite;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Studio.Program.Somente = Plataforma.PS1;
        Studio.Program.ModoLite = true;
        string liteHome = Path.GetFullPath(AppContext.BaseDirectory);
        Environment.SetEnvironmentVariable("PS1ENGINE_LITE", "1");
        Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", liteHome);
        Environment.SetEnvironmentVariable("ELF2EXE", Path.Combine(liteHome, "bin", "elf2exe.exe"));
        Studio.Program.Main(args);
    }
}
