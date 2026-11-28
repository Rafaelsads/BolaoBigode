using System;
using System.IO;
using System.Linq;
using BolaoBigode.Data;
using BolaoBigode.Domain;
using BolaoBigode.Domain.Jogos;
using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Conversao;
using BolaoBigode.Services.Geracao;

namespace BolaoBigode.Tests;

public class GeracaoETextoTests
{
    private static readonly string DiretorioJogos = Path.Combine(AppContext.BaseDirectory, "JogosAnteriores");

    private static HistoricoArquivoRepository Repositorio() => new(DiretorioJogos);

    [Theory]
    [InlineData(TipoConcurso.LotoFacil)]
    [InlineData(TipoConcurso.Quina)]
    [InlineData(TipoConcurso.DuplaSena)]
    [InlineData(TipoConcurso.DiaDeSorte)]
    [InlineData(TipoConcurso.TimeMania)]
    public void Gera_jogos_validos_para_as_demais_loterias(TipoConcurso tipo)
    {
        var loteria = CatalogoLoterias.Obter(tipo);
        var gerador = new GeradorJogos(Repositorio(), new Random(7));

        var resultado = gerador.Gerar(new JogosCaixa { TipoConcurso = tipo, TotalJogosEnviar = 10, ConsiderarAte = 100 });

        Assert.NotEmpty(resultado.JogosDaSorte);
        Assert.All(resultado.JogosDaSorte, jogo =>
        {
            var dezenas = ListaNumeros.Ler(jogo);
            Assert.Equal(resultado.QuantidadeDezenasJogoMaximoNumerosEscolher, dezenas.Count);
            Assert.All(dezenas, d => Assert.InRange(d, loteria.DezenaMinima, loteria.DezenaMaxima));
        });
    }

    [Fact]
    public void Abrir_a_tela_sem_processar_calcula_estatisticas_sem_gerar_jogos()
    {
        var resultado = new GeradorJogos(Repositorio()).Gerar(
            new JogosCaixa { TipoConcurso = TipoConcurso.MegaSena, TotalJogosEnviar = 0 });

        Assert.Empty(resultado.JogosDaSorte);
        Assert.NotEmpty(resultado.HistoricoSequenciaJogo);
    }

    [Fact]
    public void Copia_o_time_do_coracao_para_o_script_da_timemania()
    {
        var resultado = new GeradorJogos(Repositorio()).Gerar(
            new JogosCaixa { TipoConcurso = TipoConcurso.TimeMania, TotalJogosEnviar = 1, TimeManiaTimeInicio = 12 });

        Assert.Equal(12, resultado.TimeManiaTimeInicio);
    }

    [Theory]
    [InlineData("99", null)]      // fixado fora do intervalo
    [InlineData("7", "7")]        // fixado e excluído
    public void Numeros_fixados_invalidos_geram_mensagem_de_negocio(string usar, string excluir)
    {
        var gerador = new GeradorJogos(Repositorio());

        Assert.Throws<InvalidOperationException>(() => gerador.Gerar(new JogosCaixa
        {
            TipoConcurso = TipoConcurso.Quina,
            NumerosUsarNoJogoView = usar,
            NumerosIgnorarJogoView = excluir
        }));
    }

    [Fact]
    public void Considerar_ate_menor_que_considerar_de_gera_mensagem_de_negocio()
    {
        Assert.Throws<InvalidOperationException>(() => new GeradorJogos(Repositorio()).Gerar(
            new JogosCaixa { TipoConcurso = TipoConcurso.Quina, ConsiderarDe = 50, ConsiderarAte = 10 }));
    }

    [Fact]
    public void Jogo_dos_animais_com_poucos_digitos_permitidos_nao_entra_em_loop()
    {
        // Antes: "Utilizar números" com menos de 4 dígitos travava a requisição.
        var gerador = new GeradorJogoDosAnimais(Repositorio(), new Random(1));

        var resultado = gerador.Gerar(new JogosCaixa
        {
            TipoConcurso = TipoConcurso.JogoDosAnimais,
            NumerosUsarNoJogoView = "1,2"
        });

        Assert.Empty(resultado.Jogo.JogosDaSorte);
    }

    [Fact]
    public void Jogo_dos_animais_gera_milhares_validas_e_ineditas()
    {
        var gerador = new GeradorJogoDosAnimais(Repositorio(), new Random(3));

        var resultado = gerador.Gerar(new JogosCaixa { TipoConcurso = TipoConcurso.JogoDosAnimais });

        Assert.NotEmpty(resultado.Jogo.JogosDaSorte);
        Assert.NotEmpty(resultado.CentenaHistorico);
        Assert.All(resultado.Jogo.JogosDaSorte, milhar =>
        {
            var digitos = milhar.Split(',').Select(int.Parse).ToList();
            Assert.Equal(4, digitos.Count);
            Assert.All(digitos, d => Assert.InRange(d, 0, 9));
            Assert.DoesNotContain(milhar, resultado.MilharHistorico);
        });
    }

    [Fact]
    public void Dupla_sena_intercala_os_dois_sorteios()
    {
        var linhas = Repositorio().ObterLinhas(TipoConcurso.DuplaSena);
        var sorteio1 = File.ReadLines(Path.Combine(DiretorioJogos, "DuplaSenaSorteio1.txt")).First().Trim();
        var sorteio2 = File.ReadLines(Path.Combine(DiretorioJogos, "DuplaSenaSorteio2.txt")).First().Trim();

        Assert.Equal(sorteio1, linhas[0]);
        Assert.Equal(sorteio2, linhas[1]);
    }

    [Fact]
    public void Repositorio_com_diretorio_inexistente_retorna_vazio()
    {
        var repositorio = new HistoricoArquivoRepository(Path.Combine(DiretorioJogos, "nao-existe"));

        Assert.Empty(repositorio.ObterLinhas(TipoConcurso.MegaSena));
        Assert.Empty(repositorio.ObterCombinacoesHistoricas());
    }

    [Theory]
    [InlineData("", new int[0])]
    [InlineData("5", new[] { 5 })]
    [InlineData(" 5, 12 ,,33, 5 ", new[] { 5, 12, 33 })]
    public void ListaNumeros_le_texto_digitado(string texto, int[] esperado)
    {
        Assert.Equal(esperado, ListaNumeros.Ler(texto));
    }

    [Fact]
    public void ListaNumeros_rejeita_texto_nao_numerico()
    {
        Assert.Throws<FormatException>(() => ListaNumeros.Ler("1,a,3"));
    }

    [Fact]
    public void Conversor_transforma_string_da_caixa()
    {
        var resultado = ConversorStringCaixa.Converter("01 02 03 04 05 06|101112131415\n123");

        Assert.Equal(new[] { "1,2,3,4,5,6", "10,11,12,13,14,15" }, resultado.Jogos);
        Assert.Equal(1, resultado.BlocosInvalidos);
        Assert.StartsWith("1,2,3,4,5,6|", resultado.Texto);
    }
}
