using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Um registrador na tela: o nome, o valor e o símbolo do ELF (se o valor cair dentro de uma função).</summary>
public sealed record RegistradorRow(string Nome, string Valor, string Simbolo);

/// <summary>
/// Aba 🐞 Depurador (item 8, 23/10): pausar o jogo no DuckStation, ver os registradores e a memória, pôr pontos de parada
/// por endereço ou pelo nome da função e andar uma instrução por vez. Fala com o servidor GDB do DuckStation pelo
/// <see cref="GdbRemoto"/> (o mesmo protocolo do <c>tools/ps1debug</c>); os nomes vêm do <c>build/MAIN.ELF</c> do projeto.
/// </summary>
public sealed partial class DepuradorViewModel : ObservableObject, IDisposable
{
    private readonly Func<string> _projectDir;
    private GdbRemoto? _gdb;
    private ElfSimbolos? _elf;

    public ObservableCollection<RegistradorRow> Registradores { get; } = [];

    /// <summary>Os pontos de parada postos (o endereço em hex e o nome).</summary>
    public ObservableCollection<string> Pontos { get; } = [];

    private readonly List<uint> _pontos = [];

    [ObservableProperty] private string _host = "127.0.0.1";
    [ObservableProperty] private decimal _porta = GdbRemoto.Porta;
    [ObservableProperty] private bool _conectado;
    [ObservableProperty] private bool _rodando;
    [ObservableProperty] private string _status = "Abra o jogo no DuckStation (▶ Jogar) e conecte. O servidor GDB precisa de [Debug] EnableGDBServer = true.";
    [ObservableProperty] private string _pc = "";
    /// <summary>O endereço da memória (hex, com ou sem 0x, ou o nome de uma função/variável do ELF).</summary>
    [ObservableProperty] private string _enderecoMemoria = "80010000";
    [ObservableProperty] private string _memoria = "";
    /// <summary>O ponto de parada a pôr (hex ou nome).</summary>
    [ObservableProperty] private string _novoPonto = "";
    [ObservableProperty] private string? _pontoEscolhido;

    public DepuradorViewModel(Func<string> projectDir)
    {
        _projectDir = projectDir ?? throw new ArgumentNullException(nameof(projectDir));
    }

    public void Dispose()
    {
        _gdb?.Dispose();
        _gdb = null;
    }

    /// <summary>Um endereço em hex ("80012340", "0x80012340") ou um nome do ELF. null se não entendeu.</summary>
    public uint? Endereco(string texto)
    {
        string t = texto.Trim();
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t[2..];
        if (uint.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return v;
        return _elf?.EnderecoDe(texto.Trim());
    }

    private string Nome(uint v) => _elf?.NomeDe(v) ?? "";

    [RelayCommand]
    public void Conectar()
    {
        try
        {
            _gdb?.Dispose();
            _gdb = GdbRemoto.Conectar(Host, (int)Porta);
            string elf = Path.Combine(_projectDir(), "build", "MAIN.ELF");
            _elf = File.Exists(elf) ? ElfSimbolos.Ler(elf) : null;
            Conectado = true;
            Rodando = false;
            _pontos.Clear();
            Pontos.Clear();
            Status = "✔ Conectado: o jogo está pausado" + (_elf == null ? " (sem o build/MAIN.ELF: sem os nomes)" : $" ({_elf.Simbolos.Count} símbolos do MAIN.ELF)");
            Atualizar();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException)
        {
            Conectado = false;
            Status = "✖ " + ex.Message;
        }
    }

    [RelayCommand]
    public void Desconectar()
    {
        if (_gdb is { Rodando: false } && Conectado)
        {
            try
            {
                foreach (uint p in _pontos) _gdb.PontoTirar(p);
                _gdb.Continuar(); // o jogo segue depois de desconectar
            }
            catch (IOException)
            {
                // a conexão já caiu
            }
            catch (InvalidOperationException)
            {
                // o mesmo caso acima
            }
        }
        _gdb?.Dispose();
        _gdb = null;
        Conectado = false;
        Rodando = false;
        Status = "Desconectado.";
    }

    private bool Pronto(bool parado = true)
    {
        if (_gdb == null || !Conectado)
        {
            Status = "✖ conecte primeiro";
            return false;
        }
        if (parado && _gdb.Rodando)
        {
            Status = "✖ o jogo está rodando: pause antes";
            return false;
        }
        return true;
    }

    private void Falhou(Exception ex)
    {
        Status = "✖ " + ex.Message;
        if (ex is IOException)
        {
            Conectado = false;
            _gdb?.Dispose();
            _gdb = null;
        }
    }

    /// <summary>Relê os registradores e a memória (com o jogo pausado).</summary>
    [RelayCommand]
    public void Atualizar()
    {
        if (!Pronto()) return;
        try
        {
            uint?[] r = _gdb!.Registradores();
            Registradores.Clear();
            for (int i = 0; i < Math.Min(r.Length, GdbRemoto.RegPc + 1); i++)
            {
                string nome = i < 32 ? GdbRemoto.NomesGpr[i] : i switch
                {
                    GdbRemoto.RegSr => "sr", GdbRemoto.RegLo => "lo", GdbRemoto.RegHi => "hi",
                    GdbRemoto.RegBad => "bad", GdbRemoto.RegCause => "cause", _ => "pc",
                };
                Registradores.Add(new RegistradorRow(nome, r[i] is uint v ? v.ToString("X8", CultureInfo.InvariantCulture) : "--------",
                    r[i] is uint w ? Nome(w) : ""));
            }
            if (r.Length > GdbRemoto.RegPc && r[GdbRemoto.RegPc] is uint pc)
            {
                Pc = $"pc = {pc:X8} {Nome(pc)}".TrimEnd();
            }
            LerMemoria();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or FormatException)
        {
            Falhou(ex);
        }
    }

    /// <summary>256 bytes a partir do endereço, em hex e texto (16 por linha).</summary>
    [RelayCommand]
    public void LerMemoria()
    {
        if (!Pronto()) return;
        if (Endereco(EnderecoMemoria) is not uint a)
        {
            Status = $"✖ '{EnderecoMemoria}' não é um endereço em hex nem um nome do MAIN.ELF";
            return;
        }
        try
        {
            byte[] d = _gdb!.Ler(a, 256);
            var sb = new StringBuilder();
            for (int k = 0; k < d.Length; k += 16)
            {
                sb.Append(CultureInfo.InvariantCulture, $"{a + k:X8}  ");
                for (int j = 0; j < 16; j++) sb.Append(CultureInfo.InvariantCulture, $"{d[k + j]:X2} ");
                sb.Append(' ');
                for (int j = 0; j < 16; j++) sb.Append(d[k + j] is >= 32 and < 127 ? (char)d[k + j] : '.');
                sb.Append('\n');
            }
            Memoria = sb.ToString();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or FormatException)
        {
            Falhou(ex);
        }
    }

    [RelayCommand]
    public void Pausar()
    {
        if (!Pronto(parado: false)) return;
        try
        {
            string r = _gdb!.Pausar();
            Rodando = false;
            Status = "⏸ pausado (" + r + ")";
            Atualizar();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Falhou(ex);
        }
    }

    [RelayCommand]
    public void Continuar()
    {
        if (!Pronto()) return;
        try
        {
            _gdb!.Continuar();
            Rodando = true;
            Status = "▶ rodando: para no próximo ponto de parada ou no ⏸";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Falhou(ex);
        }
    }

    /// <summary>Com o jogo rodando, vê se ele parou num ponto de parada (o painel chama de tempos em tempos).</summary>
    public void VerParada(int prazoMs = 1)
    {
        if (_gdb is not { Rodando: true }) return;
        try
        {
            if (_gdb.EsperarParada(prazoMs) is string r)
            {
                Rodando = false;
                Status = "⏹ parou num ponto de parada (" + r + ")";
                Atualizar();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Falhou(ex);
        }
    }

    /// <summary>Uma instrução.</summary>
    [RelayCommand]
    public void Passo()
    {
        if (!Pronto()) return;
        try
        {
            _gdb!.Passo();
            Atualizar();
            Status = "↷ um passo: " + Pc;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Falhou(ex);
        }
    }

    [RelayCommand]
    public void PorPonto()
    {
        if (!Pronto()) return;
        if (Endereco(NovoPonto) is not uint a)
        {
            Status = $"✖ '{NovoPonto}' não é um endereço em hex nem um nome do MAIN.ELF";
            return;
        }
        try
        {
            _gdb!.PontoPor(a);
            _pontos.Add(a);
            Pontos.Add($"{a:X8} {Nome(a)}".TrimEnd());
            Status = $"● ponto de parada em {a:X8} {Nome(a)}".TrimEnd();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Falhou(ex);
        }
    }

    [RelayCommand]
    public void TirarPonto()
    {
        if (!Pronto() || PontoEscolhido == null) return;
        int i = Pontos.IndexOf(PontoEscolhido);
        if (i < 0) return;
        try
        {
            _gdb!.PontoTirar(_pontos[i]);
            _pontos.RemoveAt(i);
            Pontos.RemoveAt(i);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Falhou(ex);
        }
    }
}
