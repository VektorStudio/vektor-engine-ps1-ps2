using System;
using Ps1Engine.Core.Common;

namespace Ps1Engine.EntradaPs1;

/// <summary>A Vektor Studios do PS1: o Studio de sempre, com a tela inicial só do PlayStation 1.</summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        Studio.Program.Somente = Plataforma.PS1;
        Studio.Program.Main(args);
    }
}
