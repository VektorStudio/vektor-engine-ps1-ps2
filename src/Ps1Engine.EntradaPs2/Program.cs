using System;
using Ps1Engine.Core.Common;

namespace Ps1Engine.EntradaPs2;

/// <summary>A Vektor Studios do PS2: o Studio de sempre, com a tela inicial só do PlayStation 2.</summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Studio.Program.Somente = Plataforma.PS2;
        Studio.Program.Main(args);
    }
}
