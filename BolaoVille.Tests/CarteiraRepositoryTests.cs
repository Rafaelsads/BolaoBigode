using System;
using System.Collections.Generic;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;

namespace BolaoVille.Tests;

/// <summary>Carteira dos participantes: lançamentos automáticos dos concursos e manuais.</summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class CarteiraRepositoryTests
{
    private readonly PostgresFixture _banco;

    public CarteiraRepositoryTests(PostgresFixture banco)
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

    private void Carteiras(Action<CarteiraRepository> acao) => Carteiras(r => { acao(r); return 0; });

    private void NovoConcurso(string id) => Concursos(r => r.Salvar(new Concurso
    {
        Id = id,
        Titulo = "Concurso " + id,
        Loteria = TipoConcurso.MegaSena,
        ValorPorJogo = 6m
    }));

    private static PixParaImportar Pix(string nome, decimal valor, int minuto) =>
        new(new DateTime(2026, 11, 27, 13, minuto, 0), $"27{minuto:0000}", "CRED PIX CHAVE", nome, nome, valor);

    private ExtratoCarteira Extrato(string nome) =>
        Carteiras(r => r.ObterExtrato(r.ListarSaldos().Single(s => s.Nome == nome).ParticipanteId));

    [Fact]
    public void Importar_pix_lanca_entradas_e_a_aposta_como_saida()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 10m, 1), Pix("Ana Exemplo", 15m, 2), Pix("Bruno Teste", 20m, 3) }));

        var ana = Extrato("Ana Exemplo");

        Assert.Equal(
            new[] { (TipoLancamento.PixRecebido, 10m), (TipoLancamento.PixRecebido, 15m), (TipoLancamento.ApostaConcurso, -25m) },
            ana.Lancamentos.Select(l => (l.Tipo, l.Valor)));
        Assert.Equal(25m, ana.Entradas);
        Assert.Equal(25m, ana.Saidas);
        Assert.Equal(0m, ana.Saldo);
        Assert.All(ana.Lancamentos, l => Assert.Equal("mega", l.ConcursoId));
        Assert.Equal(new DateTime(2026, 11, 27, 13, 2, 0), ana.Lancamentos.Last().Data);   // aposta depois do último PIX
        Assert.Equal(new[] { 10m, 25m, 0m }, ana.Lancamentos.Select(l => l.SaldoApos));
    }

    [Fact]
    public void Reimportar_o_mesmo_extrato_nao_duplica_lancamentos()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 10m, 1) }));
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 10m, 1), Pix("Ana Exemplo", 5m, 2) }));

        var ana = Extrato("Ana Exemplo");

        Assert.Equal(3, ana.Lancamentos.Count);
        Assert.Equal(-15m, ana.Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso).Valor);
    }

    [Fact]
    public void Valor_avulso_e_exclusao_de_pix_acompanham_o_concurso()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 30m, 1) }));
        Concursos(r => r.SalvarParticipante("mega", "Ana Exemplo", 5m));

        var ana = Extrato("Ana Exemplo");
        Assert.Equal(5m, ana.Lancamentos.Single(l => l.Tipo == TipoLancamento.DepositoAvulso).Valor);
        Assert.Equal(-35m, ana.Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso).Valor);

        var pixId = Concursos(r => r.Obter("mega")).Pix.Single().Id;
        Concursos(r => r.ExcluirPix("mega", pixId));

        ana = Extrato("Ana Exemplo");
        Assert.DoesNotContain(ana.Lancamentos, l => l.Tipo == TipoLancamento.PixRecebido);
        Assert.Equal(-5m, ana.Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso).Valor);
        Assert.Equal(0m, ana.Saldo);
    }

    [Fact]
    public void Remover_participante_ou_excluir_concurso_tira_os_lancamentos_automaticos()
    {
        NovoConcurso("primeiro");
        NovoConcurso("segundo");
        Concursos(r => r.ImportarPix("primeiro", new[] { Pix("Ana Exemplo", 10m, 1) }));
        Concursos(r => r.ImportarPix("segundo", new[] { Pix("Ana Exemplo", 20m, 2) }));
        Concursos(r => r.SalvarParticipante("segundo", "Ana Exemplo", 3m));
        var anaId = Carteiras(r => r.ListarSaldos().Single().ParticipanteId);
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 1, 10, 0, 0), "Sobra em dinheiro", 7m));

        Concursos(r => r.RemoverParticipante("segundo", "Ana Exemplo"));
        Assert.All(Extrato("Ana Exemplo").Lancamentos.Where(l => !l.Manual), l => Assert.Equal("primeiro", l.ConcursoId));

        Concursos(r => r.Excluir("primeiro"));
        var ana = Extrato("Ana Exemplo");
        Assert.Equal(TipoLancamento.Credito, ana.Lancamentos.Single().Tipo);
        Assert.Equal(7m, ana.Saldo);
    }

    [Fact]
    public void Lancamentos_manuais_somam_no_saldo_e_so_eles_podem_ser_excluidos()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 10m, 1) }));
        var anaId = Carteiras(r => r.ListarSaldos().Single().ParticipanteId);

        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 1, 10, 0, 0), "Crédito de teste", 50m));
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 2, 10, 0, 0), "  ", -20m));

        var saldo = Carteiras(r => r.ListarSaldos()).Single();
        Assert.Equal(60m, saldo.Entradas);
        Assert.Equal(30m, saldo.Saidas);
        Assert.Equal(30m, saldo.Saldo);
        Assert.Equal(4, saldo.QuantidadeLancamentos);

        var ana = Extrato("Ana Exemplo");
        Assert.Equal("Débito manual", ana.Lancamentos.Last().Descricao);

        var pix = ana.Lancamentos.First(l => l.Tipo == TipoLancamento.PixRecebido);
        Assert.False(Carteiras(r => r.ExcluirManual(anaId, pix.Id)));
        Assert.True(Carteiras(r => r.ExcluirManual(anaId, ana.Lancamentos.Last().Id)));
        Assert.Equal(50m, Extrato("Ana Exemplo").Saldo);

        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.LancarManual(anaId, DateTime.Now, "zero", 0m)));
        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.LancarManual(anaId + 999, DateTime.Now, "x", 1m)));
    }

    [Fact]
    public void Concurso_novo_lanca_na_carteira()
    {
        NovoConcurso("mega");

        Assert.True(Concursos(r => r.Obter("mega")).LancaNaCarteira);
    }

    [Fact]
    public void Concurso_anterior_a_carteira_nao_gera_lancamentos()
    {
        NovoConcurso("antigo");
        NovoConcurso("atual");

        using (var db = _banco.CriarContexto())
        {
            db.Concursos.Single(c => c.Slug == "antigo").LancaNaCarteira = false;
            db.SaveChanges();
        }

        // Alterações no concurso antigo continuam funcionando, mas sem lançar na carteira.
        Concursos(r => r.ImportarPix("antigo", new[] { Pix("Ana Exemplo", 10m, 1) }));
        Concursos(r => r.SalvarParticipante("antigo", "Ana Exemplo", 5m));
        Concursos(r => r.ImportarPix("atual", new[] { Pix("Ana Exemplo", 20m, 2) }));

        Assert.False(Concursos(r => r.Obter("antigo")).LancaNaCarteira);
        Assert.Equal(15m, Concursos(r => r.Obter("antigo")).TotalRecebido);
        Assert.All(Extrato("Ana Exemplo").Lancamentos, l => Assert.Equal("atual", l.ConcursoId));
        Assert.Equal(20m, Extrato("Ana Exemplo").Entradas);
    }

    [Fact]
    public void Pagamento_do_premio_credita_cada_participante_ligado_ao_concurso()
    {
        NovoConcurso("quina");
        Concursos(r => r.ImportarPix("quina", new[] { Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2) }));

        var pagamento = Carteiras(r => r.LancarPremios("quina",
            new Dictionary<string, decimal> { ["ana exemplo"] = 21.25m, ["Bruno Teste"] = 63.75m, ["Carla Modelo"] = 0m },
            "Rateio do prêmio de R$ 100,00"));

        Assert.Equal(2, pagamento.Participantes);
        Assert.Equal(85m, pagamento.Total);
        Assert.Equal(pagamento, Carteiras(r => r.ObterPagamentoPremio("quina")));

        var premio = Extrato("Ana Exemplo").Lancamentos.Single(l => l.Tipo == TipoLancamento.PremioConcurso);
        Assert.Equal(21.25m, premio.Valor);
        Assert.Equal("quina", premio.ConcursoId);
        Assert.Equal("Concurso quina", premio.ConcursoTitulo);
        Assert.Equal("Rateio do prêmio de R$ 100,00", premio.Descricao);
        Assert.True(premio.Premio);
        Assert.False(premio.Manual);
        Assert.Equal(21.25m, Extrato("Ana Exemplo").Saldo);

        // Com o prêmio pago, o rateio fica travado: um PIX novo mudaria a parte de cada um.
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.ImportarPix("quina", new[] { Pix("Ana Exemplo", 5m, 3) })));
        Assert.Equal(21.25m, Extrato("Ana Exemplo").Lancamentos.Single(l => l.Premio).Valor);
        Assert.Equal(40m, Concursos(r => r.Obter("quina")).TotalRecebido);

        // Não paga duas vezes, nem pelo excluir de lançamento manual.
        Assert.Throws<InvalidOperationException>(() => Carteiras(r =>
            r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 1m }, null)));
        var anaId = Extrato("Ana Exemplo").ParticipanteId;
        Assert.False(Carteiras(r => r.ExcluirManual(anaId, premio.Id)));
    }

    [Fact]
    public void Desfazer_o_pagamento_tira_o_premio_de_todas_as_carteiras_e_permite_lancar_de_novo()
    {
        NovoConcurso("quina");
        NovoConcurso("outro");
        Concursos(r => r.ImportarPix("quina", new[] { Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2) }));
        Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 5m, ["Bruno Teste"] = 15m }, null));
        Carteiras(r => r.LancarPremios("outro", new Dictionary<string, decimal> { ["Ana Exemplo"] = 2m }, null));

        Assert.Equal(2, Carteiras(r => r.DesfazerPremios("quina")));

        Assert.Null(Carteiras(r => r.ObterPagamentoPremio("quina")));
        Assert.Equal("outro", Extrato("Ana Exemplo").Lancamentos.Single(l => l.Premio).ConcursoId);
        Assert.DoesNotContain(Extrato("Bruno Teste").Lancamentos, l => l.Premio);
        Assert.Equal(0, Carteiras(r => r.DesfazerPremios("quina")));

        var novo = Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 6m }, null));
        Assert.Equal(6m, novo.Total);
        Assert.Equal("Prêmio do concurso Concurso quina", Extrato("Ana Exemplo").Lancamentos.Single(l => l.Premio && l.ConcursoId == "quina").Descricao);
    }

    [Fact]
    public void Creditos_do_participante_trazem_premio_e_fundo_de_reserva_de_cada_concurso()
    {
        NovoConcurso("quina");
        NovoConcurso("outro");
        NovoConcurso("sem-premio");
        Concursos(r => r.ImportarPix("quina", new[] { Pix("José Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2) }));
        Concursos(r => r.ImportarPix("outro", new[] { Pix("José Exemplo", 5m, 3) }));
        Concursos(r => r.ImportarPix("sem-premio", new[] { Pix("José Exemplo", 6m, 4) }));
        Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["José Exemplo"] = 5m, ["Bruno Teste"] = 15m }, null));
        Carteiras(r => r.LancarPremios("outro", new Dictionary<string, decimal> { ["José Exemplo"] = 2.25m }, null));
        Carteiras(r => r.DistribuirReserva("quina",
            new Dictionary<string, decimal> { ["José Exemplo"] = 1.5m, ["Bruno Teste"] = 4.5m }, 6m, 0m, null));

        var creditos = Carteiras(r => r.ObterCreditosDoParticipante("  jose   EXEMPLO "));

        // Só os créditos dos concursos: as entradas dos PIX e as apostas ficam de fora.
        Assert.Equal(new[] { "outro", "quina" }, creditos.Keys.OrderBy(k => k));
        Assert.Equal(new CreditoDoParticipante(5m, 1.5m), creditos["quina"]);
        Assert.Equal(new CreditoDoParticipante(2.25m, 0m), creditos["outro"]);
        Assert.Empty(Carteiras(r => r.ObterCreditosDoParticipante("Ninguém Aqui")));
        Assert.Empty(Carteiras(r => r.ObterCreditosDoParticipante(" ")));
    }

    [Fact]
    public void Pagamento_do_premio_vale_tambem_para_concurso_anterior_a_carteira()
    {
        NovoConcurso("antigo");
        Concursos(r => r.ImportarPix("antigo", new[] { Pix("Ana Exemplo", 10m, 1) }));

        using (var db = _banco.CriarContexto())
        {
            db.Concursos.Single(c => c.Slug == "antigo").LancaNaCarteira = false;
            db.LancamentosCarteira.RemoveRange(db.LancamentosCarteira);
            db.SaveChanges();
        }

        Carteiras(r => r.LancarPremios("antigo", new Dictionary<string, decimal> { ["Ana Exemplo"] = 12.5m }, null));

        var ana = Extrato("Ana Exemplo");
        Assert.Equal(TipoLancamento.PremioConcurso, ana.Lancamentos.Single().Tipo);
        Assert.Equal(12.5m, ana.Saldo);
    }

    [Fact]
    public void Pagamento_do_premio_rejeita_concurso_inexistente_ou_sem_valores()
    {
        NovoConcurso("quina");

        Assert.Throws<InvalidOperationException>(() => Carteiras(r =>
            r.LancarPremios("nao-existe", new Dictionary<string, decimal> { ["Ana Exemplo"] = 1m }, null)));
        Assert.Throws<InvalidOperationException>(() => Carteiras(r =>
            r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 0m }, null)));
        Assert.Throws<InvalidOperationException>(() => Carteiras(r =>
            r.LancarPremios("quina", new Dictionary<string, decimal> { ["Pessoa Inexistente"] = 1m }, null)));
        Assert.Null(Carteiras(r => r.ObterPagamentoPremio("quina")));
    }

    [Fact]
    public void Saldo_em_conta_carregado_no_concurso_sai_da_carteira_com_a_aposta()
    {
        NovoConcurso("mega");
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 10m, 1) }));
        var anaId = Extrato("Ana Exemplo").ParticipanteId;
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 1, 10, 0, 0), "Prêmio", 50m));

        var saldo = Carteiras(r => r.ListarSaldosParaConcurso("mega")).Single();
        Assert.Equal((50m, 0m, 50m), (saldo.SaldoCarteira, saldo.JaCarregado, saldo.Disponivel));

        Concursos(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal> { [anaId] = saldo.Disponivel }));

        var aposta = Extrato("Ana Exemplo").Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso);
        Assert.Equal(-60m, aposta.Valor);   // PIX + saldo em conta
        Assert.Equal("Aposta no concurso (inclui R$ 50,00 do saldo em conta)", aposta.Descricao);
        Assert.Equal(0m, Extrato("Ana Exemplo").Saldo);
        Assert.Equal(60m, Concursos(r => r.Obter("mega")).Participantes.Single().Cota);

        // Já carregado continua disponível para o mesmo concurso; um crédito novo soma.
        saldo = Carteiras(r => r.ListarSaldosParaConcurso("mega")).Single();
        Assert.Equal((0m, 50m, 50m), (saldo.SaldoCarteira, saldo.JaCarregado, saldo.Disponivel));
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 2, 10, 0, 0), "Crédito", 7m));
        Concursos(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal> { [anaId] = 57m }));
        Assert.Equal(0m, Extrato("Ana Exemplo").Saldo);
        Assert.Equal(-67m, Extrato("Ana Exemplo").Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso).Valor);

        // Remover os saldos do concurso devolve o valor à carteira.
        Concursos(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal>()));
        Assert.Equal(57m, Extrato("Ana Exemplo").Saldo);
        Assert.Equal("Aposta no concurso", Extrato("Ana Exemplo").Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso).Descricao);
    }

    [Fact]
    public void Participante_so_com_saldo_em_conta_entra_no_concurso()
    {
        NovoConcurso("mega");
        NovoConcurso("outro");
        Concursos(r => r.ImportarPix("outro", new[] { Pix("Bruno Teste", 5m, 1) }));
        var brunoId = Extrato("Bruno Teste").ParticipanteId;
        Carteiras(r => r.LancarManual(brunoId, new DateTime(2026, 12, 1, 10, 0, 0), "Prêmio", 20m));

        Concursos(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal> { [brunoId] = 20m }));

        var bruno = Concursos(r => r.Obter("mega")).Participantes.Single();
        Assert.Equal((0m, 20m), (bruno.Apostado, bruno.SaldoEmConta));
        Assert.Equal(-20m, Extrato("Bruno Teste").Lancamentos.Single(l => l.Tipo == TipoLancamento.ApostaConcurso && l.ConcursoId == "mega").Valor);
        Assert.Equal(0m, Extrato("Bruno Teste").Saldo);

        // Remover o participante do concurso devolve o saldo.
        Concursos(r => r.RemoverParticipante("mega", "Bruno Teste"));
        Assert.Equal(20m, Extrato("Bruno Teste").Saldo);
        Assert.DoesNotContain(Carteiras(r => r.ListarSaldosParaConcurso("mega")), s => s.JaCarregado > 0);
    }

    [Fact]
    public void Extrato_de_participante_inexistente_e_nulo()
    {
        Assert.Null(Carteiras(r => r.ObterExtrato(12345)));
    }

    [Fact]
    public void Premio_pago_trava_o_que_define_o_rateio_ate_desfazer_o_pagamento()
    {
        NovoConcurso("quina");
        Concursos(r => r.ImportarPix("quina", new[] { Pix("Ana Exemplo", 10m, 1), Pix("Bruno Teste", 30m, 2) }));
        var anaId = Extrato("Ana Exemplo").ParticipanteId;
        Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 5m, ["Bruno Teste"] = 15m }, null));
        var pixId = Concursos(r => r.Obter("quina")).Pix.First().Id;

        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.SalvarParticipante("quina", "Ana Exemplo", 3m)));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.SalvarParticipante("quina", "Carla Modelo", 3m)));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.RemoverParticipante("quina", "Ana Exemplo")));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.ExcluirPix("quina", pixId)));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.DefinirSaldosEmConta("quina", new Dictionary<int, decimal> { [anaId] = 1m })));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.DefinirPremiosFaixa("quina", new Dictionary<int, decimal> { [2] = 3m })));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.Excluir("quina")));
        Assert.Throws<InvalidOperationException>(() => Concursos(r =>
        {
            var concurso = r.Obter("quina");
            concurso.Premio = 999m;
            r.Salvar(concurso);
        }));

        // O que não muda a divisão continua livre.
        Concursos(r =>
        {
            var concurso = r.Obter("quina");
            concurso.Titulo = "Quina de São João";
            r.Salvar(concurso);
        });

        var lido = Concursos(r => r.Obter("quina"));
        Assert.Equal("Quina de São João", lido.Titulo);
        Assert.Equal(40m, lido.TotalRecebido);
        Assert.Equal(2, lido.Pix.Count);
        Assert.Equal(20m, Carteiras(r => r.ObterPagamentoPremio("quina")).Total);

        // Desfeito o pagamento, as alterações voltam a valer.
        Carteiras(r => r.DesfazerPremios("quina"));
        Concursos(r => r.SalvarParticipante("quina", "Ana Exemplo", 3m));
        Assert.Equal(43m, Concursos(r => r.Obter("quina")).TotalRecebido);
    }

    [Fact]
    public void Nao_desfaz_premio_ja_usado_em_outro_concurso()
    {
        NovoConcurso("quina");
        NovoConcurso("seguinte");
        Concursos(r => r.ImportarPix("quina", new[] { Pix("Ana Exemplo", 10m, 1) }));
        var anaId = Extrato("Ana Exemplo").ParticipanteId;
        Carteiras(r => r.LancarPremios("quina", new Dictionary<string, decimal> { ["Ana Exemplo"] = 12m }, null));

        // O prêmio vira saldo em conta no concurso seguinte.
        Concursos(r => r.DefinirSaldosEmConta("seguinte", new Dictionary<int, decimal> { [anaId] = 12m }));
        Assert.Equal(0m, Carteiras(r => r.ObterSaldo(anaId)));

        var erro = Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.DesfazerPremios("quina")));
        Assert.Contains("Ana Exemplo", erro.Message);
        Assert.NotNull(Carteiras(r => r.ObterPagamentoPremio("quina")));

        // Tirando o saldo do concurso seguinte, o pagamento pode ser desfeito.
        Concursos(r => r.DefinirSaldosEmConta("seguinte", new Dictionary<int, decimal>()));
        Assert.Equal(1, Carteiras(r => r.DesfazerPremios("quina")));
        Assert.Equal(0m, Carteiras(r => r.ObterSaldo(anaId)));
    }

    [Fact]
    public void Nao_exclui_credito_manual_ja_usado()
    {
        NovoConcurso("mega");
        NovoConcurso("outro");
        Concursos(r => r.ImportarPix("outro", new[] { Pix("Ana Exemplo", 5m, 1) }));
        var anaId = Extrato("Ana Exemplo").ParticipanteId;
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 1, 10, 0, 0), "Crédito", 20m));
        var credito = Extrato("Ana Exemplo").Lancamentos.Single(l => l.Manual);
        Concursos(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal> { [anaId] = 15m }));

        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.ExcluirManual(anaId, credito.Id)));
        Assert.Equal(5m, Carteiras(r => r.ObterSaldo(anaId)));

        // Débito pode ser excluído sempre (só aumenta o saldo).
        Carteiras(r => r.LancarManual(anaId, new DateTime(2026, 12, 2, 10, 0, 0), "Débito", -5m));
        var debito = Extrato("Ana Exemplo").Lancamentos.Single(l => l.Tipo == TipoLancamento.Debito);
        Assert.True(Carteiras(r => r.ExcluirManual(anaId, debito.Id)));
        Assert.Equal(5m, Carteiras(r => r.ObterSaldo(anaId)));
    }
}
