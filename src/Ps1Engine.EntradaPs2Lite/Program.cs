using System;
using System.IO;
using Ps1Engine.Core.Common;

namespace Ps1Engine.EntradaPs2Lite;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Studio.Program.Somente = Plataforma.PS2;
        Studio.Program.ModoLite = true;
        string liteHome = Path.GetFullPath(AppContext.BaseDirectory);
        Environment.SetEnvironmentVariable("PS2ENGINE_LITE", "1");
        Environment.SetEnvironmentVariable("PS2ENGINE_LITE_HOME", liteHome);
        Studio.Program.Main(args);
    }
}
