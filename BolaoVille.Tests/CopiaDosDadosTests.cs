using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;

namespace BolaoVille.Tests;

/// <summary>Formato das células dos CSV da cópia dos dados.</summary>
public class CelulasDaCopiaTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("Ana Exemplo", "Ana Exemplo")]
    [InlineData("Ana; Bia", "\"Ana; Bia\"")]
    [InlineData("disse \"oi\"", "\"disse \"\"oi\"\"\"")]
    [InlineData("linha 1\nlinha 2", "\"linha 1\nlinha 2\"")]
    [InlineData("=SOMA(A1)", "'=SOMA(A1)")]
    [InlineData("+55 41", "'+55 41")]
    [InlineData("-10", "'-10")]
    [InlineData("@usuario", "'@usuario")]
    [InlineData("=SOMA(1;2)", "\"'=SOMA(1;2)\"")]
    public void Texto_vira_celula_segura_para_a_planilha(string? texto, string celula)
    {
        Assert.Equal(celula, CopiaDosDados.Texto(texto!));
    }

    [Fact]
    public void Nome_do_arquivo_tem_o_bolao_e_a_data()
    {
        Assert.Equal("bolaoville-copia-2026-12-19-0830.zip", CopiaDosDados.NomeDoArquivo("BolãoVille", new DateTime(2026, 12, 19, 8, 30, 15)));
        Assert.Equal("bolao-copia-2026-12-19-0830.zip", CopiaDosDados.NomeDoArquivo("", new DateTime(2026, 12, 19, 8, 30, 15)));
    }
}

/// <summary>"Baixar cópia dos dados": um CSV por tabela e os PDFs dos comprovantes, num ZIP.</summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class CopiaDosDadosTests
{
    private const string Natal = "quina-de-natal";

    private readonly PostgresFixture _banco;

    public CopiaDosDadosTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
    }

    [Fact]
    public void Copia_tem_um_csv_por_tabela_e_os_pdfs_dos_comprovantes()
    {
        Concursos(r => r.Salvar(new Concurso
        {
            Id = Natal,
            Titulo = "Quina de Natal",
            Loteria = TipoConcurso.Quina,
            NumeroConcurso = 6900,
            DataSorteio = new DateOnly(2026, 12, 1),
            Premio = 1_000m,
            ValorPorJogo = 2.5m,
            ApostasEfetivadas = 2,
            Resultado = "5,12,23,44,61"
        }));
        _banco.Entrar(Natal, Pix("Ana Exemplo", 20m, 1), Pix("=SOMA(1;2)", 5m, 2));
        Concursos(r =>
        {
            var concurso = r.Obter(Natal);
            concurso.Situacao = SituacaoConcurso.Encerrado;
            r.Salvar(concurso);
        });
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4 quina");
        var arquivo = Concursos(r => r.AdicionarComprovante(Natal, "recibo-quina.pdf", new MemoryStream(pdf), "1001",
            new[] { "5,12,30,40,50", "1,2,3,4,6" })).Arquivo;
        Concursos(r => { r.DefinirPremiosFaixa(Natal, new Dictionary<int, decimal> { [2] = 4.5m }); return 0; });
        Carteiras(r => r.LancarPremios(Natal, new Dictionary<string, decimal> { ["Ana Exemplo"] = 2.55m }, null));

        using (var db = _banco.CriarContexto())
        {
            new JogoFavoritoRepository(db).Adicionar(TipoConcurso.Quina, new[] { "5,4,3,2,1" });
        }

        using var zip = Copia();
        var pdfNaCopia = $"comprovantes/{Natal}/{arquivo}";

        Assert.Equal(
            new[]
            {
                "LEIA-ME.txt", "concursos.csv", "participantes.csv", "apostas.csv", "pix.csv", "jogos.csv", "fila.csv", "jogos-favoritos.csv",
                "premios-por-faixa.csv", "carteira.csv", "alteracoes.csv", "aceites-das-regras.csv", "comprovantes.csv", pdfNaCopia
            },
            zip.Entries.Select(e => e.FullName));

        // Excel em português: UTF-8 com BOM, ponto e vírgula e vírgula decimal.
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, Bytes(zip, "concursos.csv").Take(3));
        var concursos = Linhas(zip, "concursos.csv");
        Assert.StartsWith("Concurso;Título;Modalidade;Nº na Caixa;Data do sorteio;Situação;Prêmio;", concursos[0]);
        Assert.StartsWith("quina-de-natal;Quina de Natal;Quina;6900;01/12/2026;Encerrado;1000,00;2,50;2;5;10;5,12,23,44,61;Sim;", concursos[1]);

        Assert.Contains("quina-de-natal;Ana Exemplo;20,00", Linhas(zip, "apostas.csv"));
        Assert.Contains(Linhas(zip, "participantes.csv"), l => l.Contains(";\"'=SOMA(1;2)\";Não;", StringComparison.Ordinal));
        Assert.Contains(Linhas(zip, "pix.csv"), l => l.StartsWith(";27/11/2026 13:01:00;270001;CRED PIX CHAVE;Ana Exemplo;Ana Exemplo;20,00;", StringComparison.Ordinal));
        Assert.Contains($"quina-de-natal;1;5,12,30,40,50;{pdfNaCopia}", Linhas(zip, "jogos.csv"));
        Assert.Contains(Linhas(zip, "jogos-favoritos.csv"), l => l.StartsWith("Quina;1,2,3,4,5;", StringComparison.Ordinal));
        Assert.Contains("quina-de-natal;2;4,50", Linhas(zip, "premios-por-faixa.csv"));
        Assert.Contains(Linhas(zip, "carteira.csv"), l => l.Contains(";Ana Exemplo;", StringComparison.Ordinal)
            && l.Contains(";Prêmio de concurso;", StringComparison.Ordinal) && l.Contains(";quina-de-natal;2,55;", StringComparison.Ordinal));
        Assert.Contains(Linhas(zip, "alteracoes.csv"), l => l.Contains(";Prêmio lançado nas carteiras;quina-de-natal;Quina de Natal;", StringComparison.Ordinal));
        Assert.Contains(Linhas(zip, "comprovantes.csv"), l => l.StartsWith($"quina-de-natal;{pdfNaCopia};recibo-quina.pdf;{pdf.Length};", StringComparison.Ordinal)
            && l.EndsWith(";1001;2", StringComparison.Ordinal));
        Assert.Equal(pdf, Bytes(zip, pdfNaCopia));
        Assert.Contains("Para restaurar o banco do site, use o backup da hospedagem.", Encoding.UTF8.GetString(Bytes(zip, "LEIA-ME.txt")));
    }

    [Fact]
    public void Banco_vazio_gera_os_csv_so_com_o_cabecalho()
    {
        using var zip = Copia();

        Assert.Equal(13, zip.Entries.Count);
        Assert.Equal(new[] { "Id;Nome;Versão;Aceito em;Declarou 18 anos ou mais" }, Linhas(zip, "aceites-das-regras.csv"));
        Assert.Equal(new[] { "Id;Nome;Administrador (isento do limite);Cadastrado em" }, Linhas(zip, "participantes.csv"));
    }

    // ------------------------------------------------------------------

    private ZipArchive Copia()
    {
        var destino = new MemoryStream();

        using (var db = _banco.CriarContexto())
        {
            new CopiaDosDados(db).Gravar(destino, "BolãoVille", new DateTime(2026, 12, 19, 8, 30, 0));
        }

        destino.Position = 0;
        return new ZipArchive(destino, ZipArchiveMode.Read);
    }

    private static byte[] Bytes(ZipArchive zip, string nome)
    {
        using var entrada = zip.GetEntry(nome)!.Open();
        using var copia = new MemoryStream();
        entrada.CopyTo(copia);
        return copia.ToArray();
    }

    private static string[] Linhas(ZipArchive zip, string nome) =>
        Encoding.UTF8.GetString(Bytes(zip, nome)).TrimStart('\uFEFF')
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private static PixParaImportar Pix(string nome, decimal valor, int minuto) =>
        new(new DateTime(2026, 11, 27, 13, minuto, 0), $"27{minuto:0000}", "CRED PIX CHAVE", nome, nome, valor);

    private T Concursos<T>(Func<ConcursoRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ConcursoRepository(db));
    }

    private void Concursos(Action<ConcursoRepository> acao) => Concursos(r => { acao(r); return 0; });

    private T Carteiras<T>(Func<CarteiraRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new CarteiraRepository(db));
    }
}
