using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static BolaoVille.Tests.Apoio;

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
        db.Database.ExecuteSqlRaw("TRUNCATE concursos, participantes, sorteios, alteracoes, aceites_regras, jogos_favoritos RESTART IDENTITY CASCADE");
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

    /// <summary>Concurso com dois participantes vinculados com o saldo da carteira e um comprovante.</summary>
    private void CriarComParticipantes(string id, DateOnly? data = null)
    {
        Executar(r => r.Salvar(NovoConcurso(id, data)));
        _banco.Entrar(id, "Ana Exemplo", 30m);
        _banco.Entrar(id, "Bruno Teste", 50m);
        Executar(r => r.AdicionarComprovante(id, "recibo.pdf", Pdf(), "123456", JogosDoPdf));
    }

    [Fact]
    public void Grava_e_le_o_concurso_completo()
    {
        CriarComParticipantes("mega-24-2026", new DateOnly(2026, 12, 5));

        var lido = Executar(r => r.Obter("mega-24-2026"));

        Assert.Equal("Concurso mega-24-2026", lido.Titulo);
        Assert.Equal(new DateOnly(2026, 12, 5), lido.DataSorteio);
        Assert.Equal(80m, lido.TotalArrecadado);
        Assert.Equal(50m, lido.Participantes.Single(p => p.Nome == "Bruno Teste").ValorApostado);
        Assert.Equal(JogosDoPdf, lido.Jogos);
        Assert.Equal(0, lido.JogosSemComprovante);
        Assert.Equal("123456", lido.Comprovantes.Single().NumeroCompra);
        Assert.Equal(2, lido.Comprovantes.Single().QuantidadeJogos);
        Assert.Equal("1,2,3,4,5,6", lido.Resultado);
    }

    [Fact]
    public void Participantes_vem_sempre_na_mesma_ordem_e_o_centavo_do_empate_nao_muda_de_dono()
    {
        Executar(r => r.Salvar(NovoConcurso("ordem")));
        _banco.Entrar("ordem", "Zeca Teste", 10m);
        _banco.Entrar("ordem", "Ana Exemplo", 10m);
        _banco.Entrar("ordem", "Bruno Teste", 10m);

        var porObter = Executar(r => r.Obter("ordem"));
        var porListar = Executar(r => r.Listar().Single(c => c.Id == "ordem"));

        Assert.Equal(new[] { "Ana Exemplo", "Bruno Teste", "Zeca Teste" }, porObter.Participantes.Select(p => p.Nome));
        Assert.Equal(porObter.Participantes.Select(p => p.Nome), porListar.Participantes.Select(p => p.Nome));

        // 3 participantes empatados: o centavo que sobra vai sempre para a mesma pessoa.
        porObter.Premio = 0.12m;
        porListar.Premio = 0.12m;
        var a = porObter.PartesDoPremio(porObter.Premio).Select(p => (p.Participante.Nome, p.Valor));
        var b = porListar.PartesDoPremio(porListar.Premio).Select(p => (p.Participante.Nome, p.Valor));
        Assert.Equal(a, b);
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
    public void Concurso_anterior_a_carteira_le_o_valor_apostado_e_os_pix_importados_nele()
    {
        Executar(r => r.Salvar(NovoConcurso("antigo")));
        _banco.TornarAnteriorACarteira("antigo");
        _banco.IncluirNoAntigo("antigo", "Ana Exemplo", 30m, alemDoPix: 7m);

        var lido = Executar(r => r.Obter("antigo"));
        var ana = lido.Participantes.Single();

        Assert.False(lido.LancaNaCarteira);
        Assert.Equal(37m, ana.ValorApostado);
        Assert.Equal(37m, lido.TotalArrecadado);
        Assert.Equal(("Ana Exemplo", 30m), (lido.Pix.Single().Participante, lido.Pix.Single().Valor));
    }

    [Fact]
    public void Remover_participante_de_concurso_anterior_a_carteira_remove_os_pix_dele()
    {
        Executar(r => r.Salvar(NovoConcurso("antigo")));
        _banco.TornarAnteriorACarteira("antigo");
        _banco.IncluirNoAntigo("antigo", "Ana Exemplo", 30m);
        _banco.IncluirNoAntigo("antigo", "Bruno Teste", 20m);

        Executar(r => r.RemoverParticipante("antigo", "Ana Exemplo"));

        var lido = Executar(r => r.Obter("antigo"));
        Assert.Equal("Bruno Teste", lido.Participantes.Single().Nome);
        Assert.Equal("Bruno Teste", lido.Pix.Single().Participante);
    }

    [Fact]
    public void Mesmo_participante_e_reaproveitado_entre_concursos()
    {
        Executar(r => r.Salvar(NovoConcurso("primeiro")));
        Executar(r => r.Salvar(NovoConcurso("segundo")));
        _banco.Entrar("primeiro", Pix("Ana Exemplo", 30m, 1));
        _banco.Entrar("segundo", Pix("ANA  EXEMPLO", 20m, 2), Pix("Ána Exemplo", 5m, 3));

        using var db = _banco.CriarContexto();
        Assert.Equal(1, db.Participantes.Count());
        var ana = db.Participantes.Include(p => p.Apostas).Single();
        Assert.Equal(new[] { 25m, 30m }, ana.Apostas.Select(a => a.ValorApostado).OrderBy(v => v));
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
            _banco.Entrar(id, "José Exemplo", 10m);
        }

        _banco.Entrar("sem-ele", "Bruno Teste", 10m);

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
    public void Excluir_concurso_remove_apostas_jogos_e_comprovantes_e_mantem_os_pix_nas_carteiras()
    {
        CriarComParticipantes("mega");
        _banco.Entrar("mega", "Carla Modelo", 10m);
        Executar(r => r.AdicionarComprovante("mega", "a.pdf", new MemoryStream(new byte[] { 1, 2, 3 })));
        Executar(r => r.Salvar(NovoConcurso("antigo")));
        _banco.TornarAnteriorACarteira("antigo");
        _banco.IncluirNoAntigo("antigo", "Diego Ficticio", 5m);

        Executar(r => r.Excluir("mega"));
        Executar(r => r.Excluir("antigo"));

        using var db = _banco.CriarContexto();
        Assert.Null(Executar(r => r.Obter("mega")));
        Assert.Equal(0, db.Apostas.Count());
        Assert.Equal(0, db.Jogos.Count());
        Assert.Equal(0, db.Comprovantes.Count());
        Assert.Equal(0, db.ComprovantesConteudo.Count());
        Assert.Equal(3, db.PixRecebidos.Count());   // os da carteira ficam; os do concurso antigo saem com ele
        Assert.All(db.LancamentosCarteira, l => Assert.Equal(BolaoVille.Domain.Carteiras.TipoLancamento.PixRecebido, l.Tipo));
        Assert.Equal(4, db.Participantes.Count());   // pessoas continuam cadastradas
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
