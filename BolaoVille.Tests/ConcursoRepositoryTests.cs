using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BolaoVille.Tests;

/// <summary>
/// Cria um banco temporário no PostgreSQL (o do docker compose, por padrão),
/// aplica as migrações e o apaga no fim. Outro servidor pode ser usado pela
/// variável de ambiente BOLAO_TESTES_CONEXAO.
/// </summary>
public sealed class PostgresFixture : IDisposable
{
    private const string ConexaoPadrao = "Host=localhost;Port=5432;Username=bolao;Password=bolao_dev";

    public PostgresFixture()
    {
        var servidor = Environment.GetEnvironmentVariable("BOLAO_TESTES_CONEXAO") ?? ConexaoPadrao;
        Conexao = new NpgsqlConnectionStringBuilder(servidor)
        {
            Database = "bolao_testes_" + Guid.NewGuid().ToString("N")[..12]
        }.ConnectionString;

        using var db = CriarContexto();

        try
        {
            db.Database.Migrate();
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            throw new InvalidOperationException(
                "Os testes de integração precisam do PostgreSQL. Rode \"docker compose up -d\" na raiz do repositório " +
                "ou ignore-os com: dotnet test --filter Categoria!=Integracao", ex);
        }
    }

    public string Conexao { get; }

    public void Dispose()
    {
        using var db = CriarContexto();
        db.Database.EnsureDeleted();
    }

    public BolaoDbContext CriarContexto() => new(new DbContextOptionsBuilder<BolaoDbContext>()
        // Mesma estratégia de repetição do Program.cs: barra transações manuais nos testes também.
        .UseNpgsql(Conexao, npgsql => npgsql.EnableRetryOnFailure())
        .UseSnakeCaseNamingConvention()
        .Options);

    public void Limpar()
    {
        using var db = CriarContexto();
        db.Database.ExecuteSqlRaw("TRUNCATE concursos, participantes, sorteios, alteracoes RESTART IDENTITY CASCADE");
    }
}

[CollectionDefinition(Nome)]
public class BancoCollection : ICollectionFixture<PostgresFixture>
{
    public const string Nome = "PostgreSQL";
}

/// <summary>Testes do repositório contra o PostgreSQL real.</summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class ConcursoRepositoryTests
{
    private readonly PostgresFixture _banco;

    public ConcursoRepositoryTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
    }

    /// <summary>Cada operação usa um contexto novo, como acontece em cada requisição.</summary>
    private T Executar<T>(Func<ConcursoRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ConcursoRepository(db));
    }

    private void Executar(Action<ConcursoRepository> acao) => Executar(r => { acao(r); return 0; });

    private static Concurso NovoConcurso(string id, DateOnly? data = null) => new()
    {
        Id = id,
        Titulo = "Concurso " + id,
        Loteria = TipoConcurso.MegaSena,
        DataSorteio = data,
        Premio = 230_000_000m,
        ValorPorJogo = 6m,
        ApostasEfetivadas = 2,
        Resultado = "1,2,3,4,5,6"
    };

    private static readonly string[] JogosDoPdf = { "1,2,3,4,5,6", "7,8,9,10,11,12" };

    private static MemoryStream Pdf() => new("%PDF-1.4 conteudo de teste"u8.ToArray());

    private int ParticipanteId(string nome)
    {
        using var db = _banco.CriarContexto();
        var normalizado = ConcursoRepository.NormalizarNome(nome);
        return db.Participantes.Single(p => p.NomeNormalizado == normalizado).Id;
    }

    /// <summary>Concurso com dois participantes sem PIX (valor avulso), um deles com saldo em conta.</summary>
    private void CriarComParticipantes(string id, DateOnly? data = null)
    {
        Executar(r => r.Salvar(NovoConcurso(id, data)));
        Executar(r => r.SalvarParticipante(id, "Ana Exemplo", 30m));
        Executar(r => r.SalvarParticipante(id, "Bruno Teste", 50m));
        var bruno = ParticipanteId("Bruno Teste");
        Executar(r => r.DefinirSaldosEmConta(id, new Dictionary<int, decimal> { [bruno] = 1.5m }));
        Executar(r => r.AdicionarComprovante(id, "recibo.pdf", Pdf(), "123456", JogosDoPdf));
    }

    private static PixParaImportar Pix(string nome, decimal valor, int minuto, string? doc = null) =>
        new(new DateTime(2026, 11, 27, 13, minuto, 0), doc ?? $"27{minuto:0000}", "CRED PIX CHAVE", nome, nome, valor);

    [Fact]
    public void Grava_e_le_o_concurso_completo()
    {
        CriarComParticipantes("mega-24-2026", new DateOnly(2026, 12, 5));

        var lido = Executar(r => r.Obter("mega-24-2026"));

        Assert.Equal("Concurso mega-24-2026", lido.Titulo);
        Assert.Equal(new DateOnly(2026, 12, 5), lido.DataSorteio);
        Assert.Equal(80m, lido.TotalRecebido);
        Assert.Equal(81.5m, lido.TotalArrecadado);   // inclui o saldo em conta usado
        Assert.Equal(1.5m, lido.Participantes.Single(p => p.Nome == "Bruno Teste").SaldoEmConta);
        Assert.Equal(JogosDoPdf, lido.Jogos);
        Assert.Equal(0, lido.JogosSemComprovante);
        Assert.Equal("123456", lido.Comprovantes.Single().NumeroCompra);
        Assert.Equal(2, lido.Comprovantes.Single().QuantidadeJogos);
        Assert.Equal("1,2,3,4,5,6", lido.Resultado);
    }

    [Fact]
    public void Premios_por_faixa_sao_substituidos_e_mantidos_ao_salvar_o_concurso()
    {
        CriarComParticipantes("mega-25-2026");

        Executar(r => r.DefinirPremiosFaixa("mega-25-2026", new Dictionary<int, decimal> { [4] = 1_000m, [5] = 50_000m }));
        Executar(r => r.DefinirPremiosFaixa("mega-25-2026", new Dictionary<int, decimal> { [4] = 1_234.56m }));
        Executar(r => r.Salvar(r.Obter("mega-25-2026")));

        var lido = Executar(r => r.Obter("mega-25-2026"));

        Assert.Equal(new Dictionary<int, decimal> { [4] = 1_234.56m }, lido.PremiosFaixa);
    }

    [Fact]
    public void Salvar_o_concurso_mantem_participantes_e_jogos_dos_comprovantes()
    {
        CriarComParticipantes("mega");

        Executar(r =>
        {
            var concurso = r.Obter("mega");
            concurso.Jogos = new List<string> { "20,21,22,23,24,25" };
            concurso.Resultado = null;
            r.Salvar(concurso);
        });

        var lido = Executar(r => r.Obter("mega"));
        Assert.Equal(2, lido.Participantes.Count);
        Assert.Equal(JogosDoPdf, lido.Jogos);
        Assert.Null(lido.Resultado);
    }

    [Fact]
    public void Importar_pix_soma_por_participante_e_ignora_repetidos()
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));

        var primeira = Executar(r => r.ImportarPix("mega", new[]
        {
            Pix("Renato Exemplo", 10m, 1),
            Pix("Renato Exemplo", 10m, 2),
            Pix("Carla Modelo", 25m, 3)
        }));

        // Mesmo extrato enviado de novo, com um PIX novo.
        var segunda = Executar(r => r.ImportarPix("mega", new[]
        {
            Pix("Renato Exemplo", 10m, 1),
            Pix("Diego Ficticio", 15m, 4)
        }));

        Assert.Equal(new ResultadoImportacaoPix(3, 0, 45m), primeira);
        Assert.Equal(new ResultadoImportacaoPix(1, 1, 15m), segunda);

        var lido = Executar(r => r.Obter("mega"));
        Assert.Equal(60m, lido.TotalArrecadado);
        Assert.Equal(4, lido.Pix.Count);
        Assert.Equal(20m, lido.Participantes.Single(p => p.Nome == "Renato Exemplo").Apostado);
        Assert.Equal(20m, lido.Participantes.Single(p => p.Nome == "Renato Exemplo").ValorPix);
    }

    [Fact]
    public void Pix_ja_importado_informa_o_concurso()
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));
        Executar(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 30m, 1) }));

        var ja = Executar(r => r.PixJaImportados(new[] { Pix("Ana Exemplo", 30m, 1), Pix("Ana Exemplo", 30m, 2) }));

        Assert.Equal(new[] { "Concurso mega", null }, ja);
    }

    [Fact]
    public void Pix_com_valor_corrigido_na_revisao_nao_e_importado_de_novo()
    {
        // O OCR leu 80,00; o administrador corrigiu para 50,00 e importou.
        Executar(r => r.Salvar(NovoConcurso("mega")));
        Executar(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 50m, 1) }));

        // O mesmo extrato lido de novo traz o valor errado do OCR: é o mesmo lançamento.
        Assert.Equal(new[] { "Concurso mega" }, Executar(r => r.PixJaImportados(new[] { Pix("Ana Exemplo", 80m, 1) })));
        var resultado = Executar(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 80m, 1) }));

        Assert.Equal(new ResultadoImportacaoPix(0, 1, 0m), resultado);
        Assert.Equal(50m, Executar(r => r.Obter("mega")).TotalRecebido);
    }

    [Fact]
    public void Dois_pix_no_mesmo_segundo_sao_reconhecidos_cada_um_pelo_valor()
    {
        // O nº do documento do extrato é dia/hora/minuto: dois PIX no mesmo segundo têm a mesma chave.
        Executar(r => r.Salvar(NovoConcurso("mega")));
        Executar(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 10m, 1) }));

        var ja = Executar(r => r.PixJaImportados(new[] { Pix("Bruno Teste", 25m, 1), Pix("Ana Exemplo", 10m, 1) }));
        Assert.Equal(new[] { null, "Concurso mega" }, ja);

        Executar(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 25m, 1) }));
        Assert.Equal(35m, Executar(r => r.Obter("mega")).TotalRecebido);
    }

    [Fact]
    public void Pix_sem_hora_do_ofx_ou_csv_reconhece_o_importado_pelo_pdf()
    {
        // O PDF traz a hora; o OFX/CSV do mesmo extrato, às vezes, só o dia.
        Executar(r => r.Salvar(NovoConcurso("mega")));
        Executar(r => r.ImportarPix("mega", new[]
        {
            new PixParaImportar(new DateTime(2026, 11, 27, 11, 30, 48), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m)
        }));

        var ja = Executar(r => r.PixJaImportados(new[]
        {
            new PixParaImportar(new DateTime(2026, 11, 27), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m),
            new PixParaImportar(new DateTime(2026, 11, 27), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m),  // só um foi gravado
            new PixParaImportar(new DateTime(2026, 11, 27), "271131", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m),  // outro documento
            new PixParaImportar(new DateTime(2026, 11, 28), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m),  // outro dia
            new PixParaImportar(new DateTime(2026, 11, 27, 9, 0, 0), "271130", "CRED PIX CHAVE", "Ana Exemplo", "Ana Exemplo", 6m)  // os dois com hora, diferentes
        }));

        Assert.Equal(new[] { "Concurso mega", null, null, null, null }, ja);
        Assert.Empty(Executar(r => r.PixJaImportados(Array.Empty<PixParaImportar>())));
    }

    [Fact]
    public void Reconhece_o_participante_pelo_nome_cortado_do_extrato_e_pelos_pix_anteriores()
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));
        Executar(r => r.SalvarParticipante("mega", "Ana Exemplo da Silva", 10m));
        Executar(r => r.SalvarParticipante("mega", "Ana Paula", 10m));
        // PIX com o nome do extrato atribuído, na revisão, a outro nome.
        Executar(r => r.ImportarPix("mega", new[]
        {
            new PixParaImportar(new DateTime(2026, 11, 27, 13, 5, 0), "270005", "CRED PIX CHAVE", "Bruno T Souza", "Bruno Teste", 5m)
        }));

        var reconhecidos = Executar(r => r.ReconhecerParticipantes(new[] { "Ana Exemplo da Sil", "Bruno T Souza", "ANA PAULA", "Ana", "Carla Nova" }));

        Assert.Equal("Ana Exemplo da Silva", reconhecidos["Ana Exemplo da Sil"]);   // a Caixa corta em 18 letras
        Assert.Equal("Bruno Teste", reconhecidos["Bruno T Souza"]);                 // como na importação anterior
        Assert.Equal("Ana Paula", reconhecidos["ANA PAULA"]);
        Assert.Null(reconhecidos["Ana"]);                                            // nome curto não é cortado
        Assert.Null(reconhecidos["Carla Nova"]);

        Assert.Equal(new HashSet<string> { "ana paula", "bruno teste" },
            Executar(r => r.NomesCadastrados(new[] { "Ana Paula", "BRUNO TESTE", "Carla Nova" })).ToHashSet());
    }

    [Fact]
    public void Mesma_compra_ou_mesmo_pdf_nao_entram_duas_vezes()
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));
        Executar(r => r.AdicionarComprovante("mega", "a.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6" }));
        Executar(r => r.AdicionarComprovante("mega", "sem-numero.pdf", new MemoryStream(new byte[] { 1, 2, 3 }), null, new[] { "7,8,9,10,11,12" }));

        Assert.Throws<InvalidOperationException>(() =>
            Executar(r => r.AdicionarComprovante("mega", "a-de-novo.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6" })));
        Assert.Throws<InvalidOperationException>(() =>
            Executar(r => r.AdicionarComprovante("mega", "copia.pdf", new MemoryStream(new byte[] { 1, 2, 3 }), null, new[] { "7,8,9,10,11,12" })));

        Assert.Equal(2, Executar(r => r.Obter("mega")).Jogos.Count);

        // Outro arquivo sem número, do mesmo tamanho, entra normalmente.
        Executar(r => r.AdicionarComprovante("mega", "outro.pdf", new MemoryStream(new byte[] { 1, 2, 4 }), null, new[] { "13,14,15,16,17,18" }));
        Assert.Equal(3, Executar(r => r.Obter("mega")).Jogos.Count);
    }

    [Fact]
    public void Total_soma_pix_e_valor_avulso_e_recalcula_ao_excluir_pix()
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));
        Executar(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 30m, 1) }));
        Executar(r => r.SalvarParticipante("mega", "ana exemplo", 5m));   // mesma pessoa, outra grafia
        var anaId = ParticipanteId("Ana Exemplo");
        Executar(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal> { [anaId] = 2m }));

        var ana = Executar(r => r.Obter("mega")).Participantes.Single();
        Assert.Equal(35m, ana.Apostado);
        Assert.Equal(30m, ana.ValorPix);
        Assert.Equal(5m, ana.ValorAvulso);
        Assert.Equal(2m, ana.SaldoEmConta);

        var pixId = Executar(r => r.Obter("mega")).Pix.Single().Id;
        Executar(r => r.ExcluirPix("mega", pixId));
        Assert.Equal(5m, Executar(r => r.Obter("mega")).Participantes.Single().Apostado);

        // Salvar o valor avulso mantém o saldo em conta.
        Executar(r => r.SalvarParticipante("mega", "Ana Exemplo", 0m));
        Assert.Equal(2m, Executar(r => r.Obter("mega")).Participantes.Single().SaldoEmConta);

        // Sem PIX, sem valor avulso e sem saldo em conta, o participante sai do concurso.
        Executar(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal>()));
        Assert.Empty(Executar(r => r.Obter("mega")).Participantes);
    }

    [Fact]
    public void Remover_participante_remove_os_pix_dele()
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));
        Executar(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 30m, 1), Pix("Bruno Teste", 20m, 2) }));

        Executar(r => r.RemoverParticipante("mega", "Ana Exemplo"));

        var lido = Executar(r => r.Obter("mega"));
        Assert.Equal("Bruno Teste", lido.Participantes.Single().Nome);
        Assert.Equal("Bruno Teste", lido.Pix.Single().Participante);
    }

    [Fact]
    public void Saldos_em_conta_criam_participante_so_com_saldo_e_somam_com_pix()
    {
        Executar(r => r.Salvar(NovoConcurso("atual")));
        Executar(r => r.ImportarPix("atual", new[] { Pix("Ana Exemplo", 20m, 1) }));
        Executar(r => r.Salvar(NovoConcurso("outro")));
        Executar(r => r.ImportarPix("outro", new[] { Pix("Jaco Ficticio", 1m, 2) }));
        var ana = ParticipanteId("Ana Exemplo");
        var jaco = ParticipanteId("Jaco Ficticio");

        Executar(r => r.DefinirSaldosEmConta("atual", new Dictionary<int, decimal> { [ana] = 5.76m, [jaco] = 2.86m }));

        var lido = Executar(r => r.Obter("atual"));
        Assert.Equal(25.76m, lido.Participantes.Single(p => p.Nome == "Ana Exemplo").Cota);
        var jacoNoConcurso = lido.Participantes.Single(p => p.Nome == "Jaco Ficticio");
        Assert.Equal(0m, jacoNoConcurso.Apostado);
        Assert.Equal(2.86m, jacoNoConcurso.SaldoEmConta);

        // Definir de novo substitui: quem sai da lista fica sem saldo e, sem PIX, sai do concurso.
        Executar(r => r.DefinirSaldosEmConta("atual", new Dictionary<int, decimal> { [ana] = 1m }));
        lido = Executar(r => r.Obter("atual"));
        Assert.Equal("Ana Exemplo", lido.Participantes.Single().Nome);
        Assert.Equal(1m, lido.Participantes.Single().SaldoEmConta);
        Assert.Equal(20m, lido.Participantes.Single().Apostado);

        Assert.Throws<InvalidOperationException>(() =>
            Executar(r => r.DefinirSaldosEmConta("atual", new Dictionary<int, decimal> { [ana + jaco + 999] = 1m })));
    }

    [Fact]
    public void Mesmo_participante_e_reaproveitado_entre_concursos()
    {
        Executar(r => r.Salvar(NovoConcurso("primeiro")));
        Executar(r => r.Salvar(NovoConcurso("segundo")));
        Executar(r => r.ImportarPix("primeiro", new[] { Pix("Ana Exemplo", 30m, 1) }));
        Executar(r => r.ImportarPix("segundo", new[] { Pix("ANA  EXEMPLO", 20m, 2), Pix("Ána Exemplo", 5m, 3) }));

        using var db = _banco.CriarContexto();
        Assert.Equal(1, db.Participantes.Count());
        var ana = db.Participantes.Include(p => p.Apostas).Single();
        Assert.Equal(new[] { 25m, 30m }, ana.Apostas.Select(a => a.Valor).OrderBy(v => v));
    }

    [Fact]
    public void Lista_do_sorteio_mais_recente_para_o_mais_antigo()
    {
        Executar(r => r.Salvar(NovoConcurso("antigo", new DateOnly(2026, 1, 10))));
        Executar(r => r.Salvar(NovoConcurso("sem-data")));
        Executar(r => r.Salvar(NovoConcurso("recente", new DateOnly(2026, 6, 20))));

        Assert.Equal(new[] { "recente", "antigo", "sem-data" }, Executar(r => r.Listar()).Select(c => c.Id));
        Assert.Equal("recente", Executar(r => r.ObterAtual()).Id);
    }

    [Fact]
    public void Ultimo_em_aberto_pula_os_encerrados_e_sem_nenhum_aberto_e_o_mais_recente()
    {
        Executar(r => r.Salvar(NovoConcurso("aberto-antigo", new DateOnly(2026, 1, 10))));
        Executar(r => r.Salvar(NovoConcurso("aberto", new DateOnly(2026, 5, 1))));
        var encerrado = NovoConcurso("encerrado", new DateOnly(2026, 6, 20));
        encerrado.Situacao = SituacaoConcurso.Encerrado;
        Executar(r => r.Salvar(encerrado));

        Assert.Equal("encerrado", Executar(r => r.ObterAtual()).Id);
        Assert.Equal("aberto", Executar(r => r.ObterUltimoEmAberto()).Id);

        foreach (var id in new[] { "aberto-antigo", "aberto" })
        {
            var concurso = Executar(r => r.Obter(id));
            concurso.Situacao = SituacaoConcurso.Encerrado;
            Executar(r => r.Salvar(concurso));
        }

        Assert.Equal("encerrado", Executar(r => r.ObterUltimoEmAberto()).Id);
    }

    [Fact]
    public void Concursos_do_participante_pelo_nome_sem_acentos_na_ordem_dos_sorteios()
    {
        Executar(r => r.Salvar(NovoConcurso("antigo", new DateOnly(2026, 1, 10))));
        Executar(r => r.Salvar(NovoConcurso("sem-data")));
        Executar(r => r.Salvar(NovoConcurso("recente", new DateOnly(2026, 6, 20))));
        Executar(r => r.Salvar(NovoConcurso("sem-ele", new DateOnly(2026, 7, 1))));
        foreach (var id in new[] { "antigo", "sem-data", "recente" })
        {
            Executar(r => r.SalvarParticipante(id, "José Exemplo", 10m));
        }

        Executar(r => r.SalvarParticipante("sem-ele", "Bruno Teste", 10m));

        var concursos = Executar(r => r.ListarDoParticipante("  JOSE   exemplo "));

        Assert.Equal(new[] { "recente", "antigo", "sem-data" }, concursos.Select(c => c.Id));
        Assert.All(concursos, c => Assert.Equal("José Exemplo", Assert.Single(c.Participantes).Nome));
        Assert.Empty(Executar(r => r.ListarDoParticipante("José")));
        Assert.Empty(Executar(r => r.ListarDoParticipante("   ")));
    }

    [Fact]
    public void Guarda_abre_e_exclui_comprovante()
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));
        var bytes = "%PDF-1.4 conteudo de teste"u8.ToArray();

        var comprovante = Executar(r => r.AdicionarComprovante("mega", @"C:\pasta\recibo.pdf", new MemoryStream(bytes)));

        Assert.Equal("recibo.pdf", comprovante.NomeOriginal);
        Assert.Equal(bytes.Length, comprovante.Tamanho);
        Assert.Single(Executar(r => r.Obter("mega")).Comprovantes);

        using (var lido = Executar(r => r.AbrirComprovante("mega", comprovante.Arquivo)))
        {
            var copia = new MemoryStream();
            lido.CopyTo(copia);
            Assert.Equal(bytes, copia.ToArray());
        }

        // Outro concurso não abre o comprovante deste.
        Executar(r => r.Salvar(NovoConcurso("outro")));
        Assert.Null(Executar(r => r.AbrirComprovante("outro", comprovante.Arquivo)));

        Executar(r => r.ExcluirComprovante("mega", comprovante.Arquivo));
        Assert.Null(Executar(r => r.AbrirComprovante("mega", comprovante.Arquivo)));
        Assert.Empty(Executar(r => r.Obter("mega")).Comprovantes);
    }

    [Fact]
    public void Jogos_seguem_a_ordem_dos_comprovantes_e_saem_com_eles()
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));
        var primeiro = Executar(r => r.AdicionarComprovante("mega", "a.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6" }));
        Executar(r => r.AdicionarComprovante("mega", "b.pdf", Pdf(), "222", new[] { "10,20,30,40,50,60", "5,6,7,8,9,10" }));

        Assert.Equal(new[] { "1,2,3,4,5,6", "10,20,30,40,50,60", "5,6,7,8,9,10" }, Executar(r => r.Obter("mega")).Jogos);

        Executar(r => r.ExcluirComprovante("mega", primeiro.Arquivo));

        var lido = Executar(r => r.Obter("mega"));
        Assert.Equal(new[] { "10,20,30,40,50,60", "5,6,7,8,9,10" }, lido.Jogos);
        Assert.Equal("b.pdf", lido.Comprovantes.Single().NomeOriginal);
    }

    [Fact]
    public void Remove_apenas_os_jogos_digitados_sem_comprovante()
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));
        Executar(r => r.AdicionarComprovante("mega", "a.pdf", Pdf(), "111", new[] { "1,2,3,4,5,6" }));

        using (var db = _banco.CriarContexto())
        {
            var concursoId = db.Concursos.Single(c => c.Slug == "mega").Id;
            db.Jogos.Add(new JogoEntidade { ConcursoId = concursoId, Ordem = 99, Dezenas = new[] { 7, 8, 9, 10, 11, 12 } });
            db.SaveChanges();
        }

        Assert.Equal(1, Executar(r => r.Obter("mega")).JogosSemComprovante);
        Assert.Equal(1, Executar(r => r.RemoverJogosSemComprovante("mega")));

        var lido = Executar(r => r.Obter("mega"));
        Assert.Equal(new[] { "1,2,3,4,5,6" }, lido.Jogos);
        Assert.Equal(0, lido.JogosSemComprovante);
    }

    [Fact]
    public void Excluir_concurso_remove_apostas_pix_jogos_e_comprovantes()
    {
        CriarComParticipantes("mega");
        Executar(r => r.ImportarPix("mega", new[] { Pix("Carla Modelo", 10m, 1) }));
        Executar(r => r.AdicionarComprovante("mega", "a.pdf", new MemoryStream(new byte[] { 1, 2, 3 })));

        Executar(r => r.Excluir("mega"));

        using var db = _banco.CriarContexto();
        Assert.Null(Executar(r => r.Obter("mega")));
        Assert.Equal(0, db.Apostas.Count());
        Assert.Equal(0, db.Jogos.Count());
        Assert.Equal(0, db.Comprovantes.Count());
        Assert.Equal(0, db.ComprovantesConteudo.Count());
        Assert.Equal(0, db.PixRecebidos.Count());
        Assert.Equal(3, db.Participantes.Count());   // pessoas continuam cadastradas
    }

    [Theory]
    [InlineData("../fora", "0123456789abcdef0123456789abcdef.pdf")]
    [InlineData("mega", "../concurso.json")]
    [InlineData("MEGA", "0123456789abcdef0123456789abcdef.pdf")]
    public void Rejeita_identificadores_fora_do_padrao(string id, string arquivo)
    {
        Executar(r => r.Salvar(NovoConcurso("mega")));

        Assert.Null(Executar(r => r.AbrirComprovante(id, arquivo)));
        Assert.Null(Executar(r => r.Obter(id == "mega" ? "../mega" : id)));
    }

    [Fact]
    public void Banco_rejeita_percentuais_acima_de_100()
    {
        var concurso = NovoConcurso("mega");
        concurso.PercentualAdministrador = 60m;
        concurso.PercentualReserva = 50m;

        Assert.Throws<DbUpdateException>(() => Executar(r => r.Salvar(concurso)));
    }
}

/// <summary>Nome do comprovante enviado: igual no Windows e no Linux (produção).</summary>
public class NomeDoArquivoTests
{
    [Theory]
    [InlineData(@"C:\pasta\recibo.pdf", "recibo.pdf")]      // navegador que manda o caminho do Windows
    [InlineData("/home/ana/recibo.pdf", "recibo.pdf")]
    [InlineData("recibo.pdf", "recibo.pdf")]
    [InlineData("  recibo da ana.pdf ", "recibo da ana.pdf")]
    [InlineData(@"C:\pasta\", "comprovante.pdf")]
    [InlineData("", "comprovante.pdf")]
    [InlineData(null, "comprovante.pdf")]
    public void Fica_so_o_nome_do_arquivo(string? enviado, string esperado)
    {
        Assert.Equal(esperado, ConcursoRepository.NomeDoArquivo(enviado!));
    }
}
