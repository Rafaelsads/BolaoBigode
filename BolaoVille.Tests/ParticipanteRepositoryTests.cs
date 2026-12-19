using System;
using System.Collections.Generic;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;

namespace BolaoVille.Tests;

/// <summary>Cadastro dos participantes: renomear, achar e unificar cadastros duplicados.</summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class ParticipanteRepositoryTests
{
    /// <summary>Nome cortado em 18 caracteres, como vem no extrato da Caixa.</summary>
    private const string Cortado = "Ana Exemplo da Sil";
    private const string Completo = "Ana Exemplo da Silva";

    private readonly PostgresFixture _banco;

    public ParticipanteRepositoryTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
    }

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

    private T Participantes<T>(Func<ParticipanteRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ParticipanteRepository(db));
    }

    private void NovoConcurso(string id, DateOnly? data = null) => Concursos(r => r.Salvar(new Concurso
    {
        Id = id,
        Titulo = "Concurso " + id,
        Loteria = TipoConcurso.MegaSena,
        DataSorteio = data,
        ValorPorJogo = 6m
    }));

    private static PixParaImportar Pix(string nome, decimal valor, int minuto) =>
        new(new DateTime(2026, 11, 27, 13, minuto, 0), $"27{minuto:0000}", "CRED PIX CHAVE", nome, nome, valor);

    private int Id(string nome) => Participantes(r => r.Listar()).Single(p => p.Nome == nome).Id;

    [Fact]
    public void Unificar_passa_apostas_pix_e_carteira_para_o_cadastro_que_fica()
    {
        NovoConcurso("antigo", new DateOnly(2026, 11, 1));
        NovoConcurso("novo", new DateOnly(2026, 12, 1));
        Concursos(r => r.ImportarPix("antigo", new[] { Pix(Cortado, 10m, 1), Pix(Cortado, 5m, 2) }));
        Concursos(r => r.SalvarParticipante("antigo", Cortado, 3m));
        Concursos(r => r.ImportarPix("novo", new[] { Pix(Completo, 20m, 3) }));
        var cortado = Id(Cortado);
        var completo = Id(Completo);
        Carteiras(r => { r.LancarManual(cortado, new DateTime(2026, 12, 2, 10, 0, 0), "Acerto em dinheiro", 4m); return 0; });

        var saldoDosDois = Carteiras(r => r.ObterSaldo(cortado) + r.ObterSaldo(completo));
        var lancamentosDoCortado = Carteiras(r => r.ObterExtrato(cortado)).Lancamentos.Count;
        var totalAntigo = Concursos(r => r.Obter("antigo")).TotalRecebido;

        var resultado = Participantes(r => r.Unificar(completo, new[] { cortado, completo }));

        Assert.Equal(Completo, resultado.Mantido);
        Assert.Equal(new[] { Cortado }, resultado.Removidos);
        Assert.Equal((1, 2, lancamentosDoCortado), (resultado.Apostas, resultado.Pix, resultado.Lancamentos));
        Assert.DoesNotContain(Participantes(r => r.Listar()), p => p.Id == cortado);

        // O concurso antigo continua com os mesmos valores, agora no nome completo.
        var antigo = Concursos(r => r.Obter("antigo"));
        var ana = Assert.Single(antigo.Participantes);
        Assert.Equal(Completo, ana.Nome);
        Assert.Equal(18m, ana.Apostado);
        Assert.Equal(3m, ana.ValorAvulso);
        Assert.Equal(totalAntigo, antigo.TotalRecebido);
        Assert.All(antigo.Pix, p => Assert.Equal(Completo, p.Participante));
        Assert.All(antigo.Pix, p => Assert.Equal(Cortado, p.NomeExtrato));

        // Uma carteira só, com tudo dos dois.
        Assert.Equal(saldoDosDois, Carteiras(r => r.ObterSaldo(completo)));
        Assert.Null(Carteiras(r => r.ObterExtrato(cortado)));
        Assert.Contains(Carteiras(r => r.ObterExtrato(completo)).Lancamentos, l => l.Tipo == TipoLancamento.Credito && l.Valor == 4m);

        // O próximo PIX com o nome cortado cai no cadastro que ficou.
        Assert.Equal(Completo, Concursos(r => r.ReconhecerParticipantes(new[] { Cortado }))[Cortado]);
    }

    [Fact]
    public void Unificar_recusa_os_dois_no_mesmo_concurso_e_nao_muda_nada()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix(Cortado, 10m, 1), Pix(Completo, 20m, 2) }));
        var cortado = Id(Cortado);
        var completo = Id(Completo);

        var erro = Assert.Throws<InvalidOperationException>(() => Participantes(r => r.Unificar(completo, new[] { cortado })));

        Assert.Contains("Concurso mega", erro.Message);
        Assert.Equal(new[] { 10m, 20m }, Concursos(r => r.Obter("mega")).Participantes.Select(p => p.Apostado).Order());
        Assert.Equal(2, Participantes(r => r.Listar()).Count);
    }

    [Fact]
    public void Unificar_recusa_o_mesmo_cadastro_e_participante_inexistente()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix(Completo, 20m, 1) }));
        var completo = Id(Completo);

        Assert.Throws<InvalidOperationException>(() => Participantes(r => r.Unificar(completo, new[] { completo })));
        Assert.Throws<InvalidOperationException>(() => Participantes(r => r.Unificar(completo, Array.Empty<int>())));
        Assert.Throws<InvalidOperationException>(() => Participantes(r => r.Unificar(completo, new[] { completo + 1000 })));
        Assert.Single(Participantes(r => r.Listar()));
    }

    [Fact]
    public void Unificar_com_premio_pago_mantem_o_pagamento_e_o_desfazer()
    {
        NovoConcurso("quina", new DateOnly(2026, 11, 1));
        NovoConcurso("mega", new DateOnly(2026, 12, 1));
        Concursos(r => r.ImportarPix("quina", new[] { Pix(Cortado, 10m, 1), Pix("Bruno Teste", 30m, 2) }));
        Concursos(r => r.ImportarPix("mega", new[] { Pix(Completo, 6m, 3) }));
        Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { [Cortado] = 21.25m, ["Bruno Teste"] = 63.75m }, null));
        var pagamento = Carteiras(r => r.ObterPagamentoPremio("quina"));
        var completo = Id(Completo);

        var cortado = Id(Cortado);
        Participantes(r => r.Unificar(completo, new[] { cortado }));

        Assert.Equal(pagamento, Carteiras(r => r.ObterPagamentoPremio("quina")));
        var premio = Carteiras(r => r.ObterExtrato(completo)).Lancamentos.Single(l => l.Tipo == TipoLancamento.PremioConcurso);
        Assert.Equal(21.25m, premio.Valor);
        Assert.Equal("quina", premio.ConcursoId);
        Assert.Equal(2, Carteiras(r => r.DesfazerPremios("quina")));
    }

    [Fact]
    public void Unificar_junta_uma_cadeia_de_nomes_cortados_de_uma_vez()
    {
        NovoConcurso("a", new DateOnly(2026, 10, 1));
        NovoConcurso("b", new DateOnly(2026, 11, 1));
        NovoConcurso("c", new DateOnly(2026, 12, 1));
        Concursos(r => r.ImportarPix("a", new[] { Pix(Cortado, 10m, 1) }));
        Concursos(r => r.ImportarPix("b", new[] { Pix(Completo, 20m, 2) }));
        Concursos(r => r.ImportarPix("c", new[] { Pix("Ana Exemplo da Silva Lima", 30m, 3) }));
        var lima = Id("Ana Exemplo da Silva Lima");

        var resultado = Participantes(r => r.Unificar(lima, new[] { Id(Cortado), Id(Completo), lima }));

        Assert.Equal(new[] { Cortado, Completo }, resultado.Removidos.Order());
        Assert.Equal((2, 2), (resultado.Apostas, resultado.Pix));
        var ana = Assert.Single(Participantes(r => r.Listar()));
        Assert.Equal((lima, 60m, 3), (ana.Id, ana.Apostado, ana.Concursos.Count));
    }

    [Fact]
    public void Unificar_recusa_dois_dos_removidos_no_mesmo_concurso()
    {
        NovoConcurso("a", new DateOnly(2026, 11, 1));
        NovoConcurso("b", new DateOnly(2026, 12, 1));
        Concursos(r => r.ImportarPix("a", new[] { Pix(Cortado, 10m, 1), Pix(Completo, 20m, 2) }));
        Concursos(r => r.ImportarPix("b", new[] { Pix("Ana Exemplo da Silva Lima", 30m, 3) }));
        var lima = Id("Ana Exemplo da Silva Lima");

        var erro = Assert.Throws<InvalidOperationException>(() =>
            Participantes(r => r.Unificar(lima, new[] { Id(Cortado), Id(Completo) })));

        Assert.Contains("Concurso a", erro.Message);
        Assert.Equal(3, Participantes(r => r.Listar()).Count);
        Assert.Equal(2, Concursos(r => r.Obter("a")).Participantes.Count);
    }

    [Fact]
    public void Renomear_troca_o_nome_em_todos_os_concursos()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix(Cortado, 10m, 1) }));
        var id = Id(Cortado);

        var resultado = Participantes(r => r.Renomear(id, "  Ana   Exemplo da Silveira "));

        Assert.Equal(new ResultadoRenomear("Ana Exemplo da Silveira", null), resultado);
        Assert.Equal(id, Id("Ana Exemplo da Silveira"));
        Assert.Equal("Ana Exemplo da Silveira", Concursos(r => r.Obter("mega")).Participantes.Single().Nome);
        Assert.Contains("ana exemplo da silveira", Concursos(r => r.NomesCadastrados(new[] { "Ána Exemplo da Silveira" })));
    }

    [Fact]
    public void Renomear_so_com_outras_maiusculas_e_acentos_fica_no_mesmo_cadastro()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix("ana exemplo", 10m, 1) }));
        var id = Id("ana exemplo");

        Assert.Equal(new ResultadoRenomear("Ána Exemplo", null), Participantes(r => r.Renomear(id, "Ána Exemplo")));
        Assert.Equal(id, Id("Ána Exemplo"));
    }

    [Fact]
    public void Renomear_para_o_nome_de_outro_nao_grava_e_indica_o_outro()
    {
        NovoConcurso("a");
        NovoConcurso("b");
        Concursos(r => r.ImportarPix("a", new[] { Pix(Cortado, 10m, 1) }));
        Concursos(r => r.ImportarPix("b", new[] { Pix(Completo, 20m, 2) }));
        var cortado = Id(Cortado);

        var resultado = Participantes(r => r.Renomear(cortado, "ana exemplo da SILVA"));

        Assert.Equal(Id(Completo), resultado.MesmoNomeId);
        Assert.Equal(cortado, Id(Cortado));
        Assert.Equal(2, Participantes(r => r.Listar()).Count);
    }

    [Fact]
    public void Renomear_recusa_nome_vazio_ou_longo_e_participante_inexistente()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix(Completo, 20m, 1) }));
        var id = Id(Completo);

        Assert.Throws<ArgumentException>(() => Participantes(r => r.Renomear(id, "   ")));
        Assert.Throws<ArgumentException>(() => Participantes(r => r.Renomear(id, new string('a', ParticipanteRepository.TamanhoMaximoNome + 1))));
        Assert.Throws<InvalidOperationException>(() => Participantes(r => r.Renomear(id + 1000, "Outro Nome")));
        Assert.Equal(Completo, Participantes(r => r.Listar()).Single().Nome);
    }

    [Fact]
    public void Listar_traz_concursos_valor_apostado_e_carteira()
    {
        NovoConcurso("antigo", new DateOnly(2026, 10, 1));
        NovoConcurso("novo", new DateOnly(2026, 12, 1));

        using (var db = _banco.CriarContexto())
        {
            db.Concursos.Single(c => c.Slug == "antigo").LancaNaCarteira = false;
            db.SaveChanges();
        }

        Concursos(r => r.ImportarPix("antigo", new[] { Pix(Completo, 10m, 1), Pix("Bruno Teste", 7m, 2) }));
        Concursos(r => r.ImportarPix("novo", new[] { Pix(Completo, 20m, 3) }));

        var lista = Participantes(r => r.Listar());

        Assert.Equal(new[] { Completo, "Bruno Teste" }, lista.Select(p => p.Nome));
        var ana = lista[0];
        Assert.Equal(new[] { "novo", "antigo" }, ana.Concursos.Select(c => c.Id));
        Assert.Equal(30m, ana.Apostado);
        Assert.True(ana.TemCarteira);
        Assert.Equal(0m, ana.SaldoCarteira);

        // Só participou de concurso anterior à carteira.
        var bruno = lista[1];
        Assert.Equal("antigo", Assert.Single(bruno.Concursos).Id);
        Assert.Equal(7m, bruno.Apostado);
        Assert.False(bruno.TemCarteira);

        var sozinho = Participantes(r => r.Obter(ana.Id));
        Assert.Equal((Completo, 30m, 2), (sozinho.Nome, sozinho.Apostado, sozinho.Concursos.Count));
        Assert.Null(Participantes(r => r.Obter(ana.Id + bruno.Id + 1000)));
    }

    [Fact]
    public void Busca_por_parte_do_nome_sem_acentos_com_o_nome_exato_primeiro()
    {
        NovoConcurso("mega", new DateOnly(2026, 12, 1));
        foreach (var nome in new[] { "Adriana Exemplo", "Ana", "Ana Lúcia Teste", "Bruno Teste", "Fulana Saiu" })
        {
            Concursos(r => r.SalvarParticipante("mega", nome, 6m));
        }

        // Sem aposta em nenhum concurso, o cadastro fica fora da busca pública.
        Concursos(r => r.RemoverParticipante("mega", "Fulana Saiu"));

        Assert.Equal(new[] { "Ana", "Adriana Exemplo", "Ana Lúcia Teste" }, Participantes(r => r.BuscarNomes("ANA", 10)));
        Assert.Equal(new[] { "Ana Lúcia Teste" }, Participantes(r => r.BuscarNomes("lucia", 10)));
        Assert.Equal(new[] { "Ana Lúcia Teste", "Bruno Teste" }, Participantes(r => r.BuscarNomes("  TESTE ", 10)));
        Assert.Equal(new[] { "Ana", "Adriana Exemplo" }, Participantes(r => r.BuscarNomes("ana", 2)));
        Assert.Empty(Participantes(r => r.BuscarNomes("saiu", 10)));
        Assert.Empty(Participantes(r => r.BuscarNomes("%", 10)));
        Assert.Empty(Participantes(r => r.BuscarNomes(" ", 10)));
    }

    [Fact]
    public void Grupos_de_duplicados_juntam_os_nomes_cortados_pelo_extrato()
    {
        NovoConcurso("a", new DateOnly(2026, 11, 1));
        NovoConcurso("b", new DateOnly(2026, 12, 1));
        NovoConcurso("c", new DateOnly(2026, 12, 15));
        Concursos(r => r.ImportarPix("a", new[]
        {
            Pix(Cortado, 10m, 1),
            Pix("Carla Modelo Tes", 5m, 2),
            Pix("Carla Modelo Teste", 6m, 3),
            Pix("Bruno", 7m, 4),
            Pix("Eva Exemplo Pass", 4m, 8)
        }));
        Concursos(r => r.ImportarPix("b", new[]
        {
            Pix(Completo, 20m, 5),
            Pix("Bruno Teste", 8m, 6),
            Pix("Davi Souza Lima Neto", 9m, 7),
            Pix("Eva Exemplo Passarine", 3m, 10),
            Pix("Eva Exemplo Passerine", 3m, 11)
        }));
        Concursos(r => r.ImportarPix("c", new[] { Pix("Ana Exemplo da Silva Lima", 2m, 9) }));

        var grupos = ParticipanteRepository.GruposDeDuplicados(Participantes(r => r.Listar()));

        // "Bruno" é curto demais para ter sido cortado. A cadeia da Ana vira um grupo só, com o nome
        // mais completo primeiro; os dois Carla estão no mesmo concurso; as duas Eva com o mesmo começo.
        Assert.Collection(grupos,
            ana =>
            {
                Assert.Equal(new[] { "Ana Exemplo da Silva Lima", Completo, Cortado }, ana.Cadastros.Select(c => c.Nome));
                Assert.Empty(ana.NoMesmoConcurso);
            },
            carla =>
            {
                Assert.Equal(new[] { "Carla Modelo Teste", "Carla Modelo Tes" }, carla.Cadastros.Select(c => c.Nome));
                Assert.Equal("a", Assert.Single(carla.NoMesmoConcurso).Concurso.Id);
            },
            eva =>
            {
                Assert.Equal(new[] { "Eva Exemplo Passarine", "Eva Exemplo Passerine", "Eva Exemplo Pass" }, eva.Cadastros.Select(c => c.Nome));
                var conflito = Assert.Single(eva.NoMesmoConcurso);
                Assert.Equal(("Eva Exemplo Passarine", "Eva Exemplo Passerine", "b"), (conflito.Um.Nome, conflito.Outro.Nome, conflito.Concurso.Id));
            });
    }
}
