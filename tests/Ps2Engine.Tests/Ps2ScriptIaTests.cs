using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Producao;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O script Lua do jogo gerado pelo Qwen2.5-Coder-14B (Ps2ScriptIa): o bloco de Lua sai da resposta, o Lua de 32 bits
/// do PC confere com a API imitada do jogo, um erro volta ao modelo para ele corrigir, e (com o modelo e as ferramentas
/// na máquina) o script gerado roda no jogo de verdade no Play! (LUAJOGO OK).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2ScriptIaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2lua_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2ScriptIaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    /// <summary>O llama.cpp de mentira (as respostas em fila) e o resto (o Lua do PC) de verdade.</summary>
    private sealed class LlamaFalso : IIaExecutor
    {
        private readonly IaExecutorProcesso _real = new();
        public Queue<string> Respostas { get; } = new();
        public List<string> Prompts { get; } = [];

        public Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente, TimeSpan limite,
            CancellationToken cancelar, Action<string>? linha = null)
        {
            if (!Path.GetFileName(programa).StartsWith("llama", StringComparison.Ordinal)) return _real.RodarAsync(programa, argumentos, ambiente, limite, cancelar, linha);
            Prompts.Add(argumentos[argumentos.ToList().IndexOf("-p") + 1]);
            return Task.FromResult(new IaExecucao(0, Respostas.Dequeue(), "", false));
        }
    }

    [Fact]
    public void LuaBlockIsTakenFromTheAnswer()
    {
        Assert.Equal("function quadro(n) end\n", Ps2ScriptIa.ExtrairLua("Aqui:\n```lua\nfunction quadro(n) end\n```\nPronto. [end of text]"));
        Assert.Equal("x = 1\n", Ps2ScriptIa.ExtrairLua("```\nx = 1\n```"));
        Assert.Equal("local a = 2\n", Ps2ScriptIa.ExtrairLua("```lua\nlocal a = 2\n")); // a resposta parou no meio do bloco
        string p = Ps2Scr();
        Assert.Contains("<|im_start|>system", p, StringComparison.Ordinal);
        Assert.Contains("\"triangulo\"", p, StringComparison.Ordinal); // os nomes dos botões do script.c
        Assert.Contains("NÃO existem io, os", p, StringComparison.Ordinal);
        Assert.EndsWith("<|im_start|>assistant\n", p, StringComparison.Ordinal);
        static string Ps2Scr() => Ps2ScriptIa.Prompt("conte os pulos");
    }

    [Fact]
    public async Task AnErrorGoesBackToTheModelAndTheFixPasses()
    {
        var x = new LlamaFalso();
        var ia = new Ps2ScriptIa(Raiz.Repo(), x);
        if (!File.Exists(ia.LuaPc)) return; // sem o Lua do PC (sh tools/ps2_setup/lua_pc.sh): o gate ps2 cobre
        // 1ª resposta: um botão que não existe no jogo; 2ª: o certo
        x.Respostas.Enqueue("```lua\nfunction quadro(n)\n  if ps2.botao(\"pular\") then ps2.log(\"pulou\") end\nend\n```");
        x.Respostas.Enqueue("```lua\nlocal pulos = 0\nfunction quadro(n)\n  if ps2.botao(\"x\") then pulos = pulos + 1 end\n  ps2.texto(3, 24, 80, string.format(\"pulos %d\", pulos))\nend\n```");
        if (!File.Exists(ia.ArquivoModelo) || !File.Exists(IaFerramentas.DoRepositorio(Raiz.Repo()).Llama))
        {
            Assert.NotEmpty(ia.Falta()); // sem o modelo, o Gerar diz o que falta; a conferência ainda é provada
            (bool ok0, string l0) = await ia.Conferir("function quadro(n) if ps2.botao(\"pular\") then end end\n");
            Assert.False(ok0);
            Assert.Contains("botão desconhecido", l0, StringComparison.Ordinal);
            return;
        }
        Ps2ScriptGerado r = await ia.Gerar("conte os pulos do jogador e mostre na linha 3");
        Assert.True(r.Ok, string.Join("\n", r.Log));
        Assert.Equal(2, r.Tentativas);
        Assert.Contains("botão desconhecido", x.Prompts[1], StringComparison.Ordinal); // o erro voltou para o modelo
        Assert.StartsWith("VALIDO quadros=300", r.Conferencia, StringComparison.Ordinal);
        Assert.Contains("pulos %d", r.Script, StringComparison.Ordinal);
    }

    [FactEmulador]
    public async Task RealModelWritesAScriptThatRunsInTheGame()
    {
        // com o Qwen2.5-Coder-14B, o Lua do PC e as ferramentas do PS2: o script gerado passa na conferência e roda no
        // jogo de verdade (o LUAJOGO do Play!)
        var ia = new Ps2ScriptIa(Raiz.Repo(), new IaExecutorProcesso());
        if (ia.Falta().Count > 0 || !_f.Pronto) return;
        Ps2ScriptGerado r = await ia.Gerar("Mostre na linha 3 do HUD quantas vezes o jogador apertou X para pular. " +
                                          "Com o botão quadrado, zere a conta e escreva no registro (ps2.log) 'zerou'.");
        Assert.True(r.Ok, r.Conferencia + "\n" + string.Join("\n", r.Log) + "\n" + r.Script);
        string p = Ps2Projeto.Criar(_f, _dir, "JogoLuaIa");
        Directory.CreateDirectory(Path.Combine(p, "scripts"));
        File.WriteAllText(Path.Combine(p, "scripts", "jogo.lua"), r.Script);
        Ps2Build b = Ps2Projeto.Compilar(_f, p);
        Assert.True(b.Ok, string.Join("\n", b.Problemas.Concat(b.Log.TakeLast(10))));
        using TravaEmulador trava = TravaEmulador.Pegar("ps2", nameof(RealModelWritesAScriptThatRunsInTheGame)); // DT-498
        Ps2Execucao e = Ps2Projeto.Rodar(_f, b.Elf!, TimeSpan.FromSeconds(120));
        Assert.Contains(e.Linhas, l => l.StartsWith("PS2ENGINE:LUAJOGO OK", StringComparison.Ordinal));
        Assert.DoesNotContain(e.Linhas, l => l.Contains("LUAJOGO FAIL", StringComparison.Ordinal));
    }
}
