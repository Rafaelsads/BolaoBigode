using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using BolaoVille.Data;
using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace BolaoVille.Tests;

/// <summary>
/// Registro de alterações: cada operação com dinheiro, rateio ou cadastro
/// deixa um registro, gravado junto com a própria alteração.
/// </summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class RegistroAlteracoesTests
{
    private const string IpDoAdmin = "203.0.113.7";

    private static readonly IOrigemAlteracao Origem = new OrigemFixa();

    private readonly PostgresFixture _banco;

    public RegistroAlteracoesTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
    }

    private sealed class OrigemFixa : IOrigemAlteracao
    {
        public string Ip => IpDoAdmin;
    }

    [Fact]
    public void Concurso_criado_alterado_e_excluido_fica_no_registro()
    {
        var criado = Uma(() => Concursos(r => r.Salvar(NovoConcurso("mega"))));
        Assert.Equal(AcaoAdmin.CriarConcurso, criado.Acao);
        Assert.Equal("mega", criado.ConcursoSlug);
        Assert.Equal("Concurso mega", criado.ConcursoTitulo);
        Assert.Equal(IpDoAdmin, criado.Ip);
        Assert.Equal($"Mega-Sena nº 2954, sorteio 31/12/2026, situação Arrecadando, prêmio {Reais(0)}, jogo {Reais(6)}, " +
            "administrador 5%, reserva 10%", criado.Detalhe);
        Assert.InRange(criado.RegistradoEm, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(1));

        // Salvar sem mudar nada não registra.
        Assert.Empty(Novas(() => Concursos(r => r.Salvar(NovoConcurso("mega")))));

        var alterado = Uma(() => Concursos(r =>
        {
            var concurso = NovoConcurso("mega");
            concurso.Situacao = SituacaoConcurso.Encerrado;
            concurso.Premio = 1500m;
            concurso.PercentualReserva = 7.5m;
            concurso.Resultado = "4,10,28,34,49,59";
            r.Salvar(concurso);
        }));
        Assert.Equal(AcaoAdmin.AlterarConcurso, alterado.Acao);
        Assert.Equal($"Situação: Arrecadando → Encerrado; Prêmio: {Reais(0)} → {Reais(1500)}; % da reserva: 10% → 7,5%; " +
            "Resultado: — → 04 10 28 34 49 59", alterado.Detalhe);

        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 20m, 1) }));
        var excluido = Uma(() => Concursos(r => r.Excluir("mega")));
        Assert.Equal(AcaoAdmin.ExcluirConcurso, excluido.Acao);
        Assert.Equal("Concurso mega", excluido.ConcursoTitulo);
        Assert.Equal(20m, excluido.Valor);
        Assert.Equal($"1 participante, 1 PIX, recebido {Reais(20)} (PIX e avulso), saldo em conta {Reais(0)}, 0 comprovantes, " +
            "situação Encerrado", excluido.Detalhe);
        Assert.Null(Concursos(r => r.Obter("mega")));

        // O registro do concurso continua depois de ele ser excluído.
        Assert.Equal(new[] { AcaoAdmin.CriarConcurso, AcaoAdmin.AlterarConcurso, AcaoAdmin.ImportarPix, AcaoAdmin.ExcluirConcurso },
            Registro().Select(a => a.Acao));
    }

    [Fact]
    public void Pix_e_participantes_ficam_no_registro()
    {
        Concursos(r => r.Salvar(NovoConcurso("mega")));

        var importados = Uma(() => Concursos(r => r.ImportarPix("mega", new[] { Pix("Bruno Teste", 10m, 2), Pix("Ana Exemplo", 20m, 1) })));
        Assert.Equal(AcaoAdmin.ImportarPix, importados.Acao);
        Assert.Equal("mega", importados.ConcursoSlug);
        Assert.Null(importados.Participante);
        Assert.Equal(30m, importados.Valor);
        Assert.Equal($"2 PIX: Ana Exemplo {Reais(20)}; Bruno Teste {Reais(10)}", importados.Detalhe);

        // Os mesmos PIX de novo: nada importado, nada registrado.
        Assert.Empty(Novas(() => Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 20m, 1) }))));

        var um = Uma(() => Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 20m, 1), Pix("Ana Exemplo", 5m, 3) })));
        Assert.Equal("Ana Exemplo", um.Participante);
        Assert.Equal(5m, um.Valor);
        Assert.Equal($"1 PIX: Ana Exemplo {Reais(5)}. 1 ignorado (já importado ou repetido)", um.Detalhe);

        var pixId = Concursos(r => r.Obter("mega")).Pix.Single(p => p.Valor == 5m).Id;
        var pixExcluido = Uma(() => Concursos(r => r.ExcluirPix("mega", pixId)));
        Assert.Equal(AcaoAdmin.ExcluirPix, pixExcluido.Acao);
        Assert.Equal("Ana Exemplo", pixExcluido.Participante);
        Assert.Equal(5m, pixExcluido.Valor);
        Assert.Equal("PIX de 27/11/2026 13:03, doc. 270003, nome no extrato: Ana Exemplo", pixExcluido.Detalhe);

        var entrou = Uma(() => Concursos(r => r.SalvarParticipante("mega", "Davi Avulso", 6m)));
        Assert.Equal(AcaoAdmin.SalvarParticipante, entrou.Acao);
        Assert.Equal("Davi Avulso", entrou.Participante);
        Assert.Equal(6m, entrou.Valor);
        Assert.Equal($"Entrou no concurso com {Reais(6)} de valor avulso", entrou.Detalhe);

        var mudou = Uma(() => Concursos(r => r.SalvarParticipante("mega", "Davi Avulso", 8m)));
        Assert.Equal($"Valor avulso: {Reais(6)} → {Reais(8)}", mudou.Detalhe);

        // O mesmo valor, ou alguém novo sem valor: o concurso não muda.
        Assert.Empty(Novas(() => Concursos(r => r.SalvarParticipante("mega", "Davi Avulso", 8m))));
        Assert.Empty(Novas(() => Concursos(r => r.SalvarParticipante("mega", "Eva Sem Valor", 0m))));

        var saiu = Uma(() => Concursos(r => r.SalvarParticipante("mega", "Davi Avulso", 0m)));
        Assert.Equal($"Valor avulso: {Reais(8)} → {Reais(0)} (saiu do concurso)", saiu.Detalhe);

        var removido = Uma(() => Concursos(r => r.RemoverParticipante("mega", "Ana Exemplo")));
        Assert.Equal(AcaoAdmin.RemoverParticipante, removido.Acao);
        Assert.Equal("Ana Exemplo", removido.Participante);
        Assert.Equal(20m, removido.Valor);
        Assert.Equal($"Tinha 1 PIX ({Reais(20)}), avulso de {Reais(0)} e saldo em conta de {Reais(0)}", removido.Detalhe);

        // Quem já não está no concurso: nada a registrar.
        Assert.Empty(Novas(() => Concursos(r => r.RemoverParticipante("mega", "Ana Exemplo"))));
    }

    [Fact]
    public void Detalhe_longo_e_cortado_no_tamanho_da_coluna()
    {
        Concursos(r => r.Salvar(NovoConcurso("mega")));
        var pix = Enumerable.Range(1, 120)
            .Select(i => new PixParaImportar(new DateTime(2026, 11, 27, 13, 0, 0).AddMinutes(i), $"9{i:00000}", "CRED PIX CHAVE",
                $"Participante {i:000} Sobrenome Comprido", $"Participante {i:000} Sobrenome Comprido", 1m))
            .ToList();

        var importados = Uma(() => Concursos(r => r.ImportarPix("mega", pix)));

        Assert.Equal(120m, importados.Valor);
        Assert.Equal(RegistroDeAlteracoes.TamanhoDetalhe, importados.Detalhe!.Length);
        Assert.StartsWith($"120 PIX: Participante 001 Sobrenome Comprido {Reais(1)}; ", importados.Detalhe);
        Assert.EndsWith("…", importados.Detalhe);
    }

    [Fact]
    public void Saldos_em_conta_premios_por_faixa_e_comprovantes_ficam_no_registro()
    {
        Concursos(r => r.Salvar(NovoConcurso("mega")));
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 20m, 1), Pix("Bruno Teste", 10m, 2) }));
        var ana = Id("Ana Exemplo");
        var bruno = Id("Bruno Teste");
        Carteiras(r => r.LancarManual(ana, new DateTime(2026, 12, 1, 10, 0, 0), "Troco", 10m));
        Carteiras(r => r.LancarManual(bruno, new DateTime(2026, 12, 1, 10, 0, 0), "Troco", 4m));

        var saldos = Uma(() => Concursos(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal> { [bruno] = 4m, [ana] = 10m })));
        Assert.Equal(AcaoAdmin.DefinirSaldosEmConta, saldos.Acao);
        Assert.Null(saldos.Participante);
        Assert.Equal(14m, saldos.Valor);
        Assert.Equal($"Ana Exemplo: {Reais(0)} → {Reais(10)}; Bruno Teste: {Reais(0)} → {Reais(4)}", saldos.Detalhe);

        var menos = Uma(() => Concursos(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal> { [ana] = 10m })));
        Assert.Equal("Bruno Teste", menos.Participante);
        Assert.Equal(10m, menos.Valor);
        Assert.Equal($"Bruno Teste: {Reais(4)} → {Reais(0)}", menos.Detalhe);
        Assert.Empty(Novas(() => Concursos(r => r.DefinirSaldosEmConta("mega", new Dictionary<int, decimal> { [ana] = 10m }))));

        var faixas = Uma(() => Concursos(r => r.DefinirPremiosFaixa("mega", new Dictionary<int, decimal> { [5] = 50m, [6] = 1000m })));
        Assert.Equal(AcaoAdmin.DefinirPremiosFaixa, faixas.Acao);
        Assert.Null(faixas.Valor);
        Assert.Equal($"6 acertos: sem valor → {Reais(1000)}; 5 acertos: sem valor → {Reais(50)}", faixas.Detalhe);

        var trocadas = Uma(() => Concursos(r => r.DefinirPremiosFaixa("mega", new Dictionary<int, decimal> { [5] = 60m, [4] = 5m })));
        Assert.Equal($"6 acertos: {Reais(1000)} → sem valor; 5 acertos: {Reais(50)} → {Reais(60)}; 4 acertos: sem valor → {Reais(5)}", trocadas.Detalhe);
        Assert.Empty(Novas(() => Concursos(r => r.DefinirPremiosFaixa("mega", new Dictionary<int, decimal> { [5] = 60m, [4] = 5m }))));

        string arquivo = null!;
        var enviado = Uma(() => arquivo = Concursos(r => r.AdicionarComprovante("mega", @"C:\pasta\recibo.pdf", Pdf("a"), "1001",
            new[] { "1,2,3,4,5,6", "7,8,9,10,11,12" })).Arquivo);
        Assert.Equal(AcaoAdmin.EnviarComprovante, enviado.Acao);
        Assert.Equal("recibo.pdf, compra nº 1001, 2 jogos", enviado.Detalhe);

        var comprovanteExcluido = Uma(() => Concursos(r => r.ExcluirComprovante("mega", arquivo)));
        Assert.Equal(AcaoAdmin.ExcluirComprovante, comprovanteExcluido.Acao);
        Assert.Equal("mega", comprovanteExcluido.ConcursoSlug);
        Assert.Equal("recibo.pdf, compra nº 1001, 2 jogos", comprovanteExcluido.Detalhe);
        Assert.Empty(Concursos(r => r.Obter("mega")).Comprovantes);
        Assert.Empty(Novas(() => Concursos(r => r.ExcluirComprovante("mega", arquivo))));
    }

    [Fact]
    public void Carteira_e_pagamento_do_premio_ficam_no_registro()
    {
        Concursos(r => r.Salvar(NovoConcurso("mega")));
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 20m, 1), Pix("Bruno Teste", 10m, 2) }));
        var ana = Id("Ana Exemplo");

        var credito = Uma(() => Carteiras(r => r.LancarManual(ana, new DateTime(2026, 12, 1, 10, 30, 0), "Acerto de troco", 7.5m)));
        Assert.Equal(AcaoAdmin.LancarManual, credito.Acao);
        Assert.Null(credito.ConcursoSlug);
        Assert.Equal("Ana Exemplo", credito.Participante);
        Assert.Equal(7.5m, credito.Valor);
        Assert.Equal("Crédito manual de 01/12/2026 10:30: Acerto de troco", credito.Detalhe);
        Assert.Equal(IpDoAdmin, credito.Ip);

        var debito = Uma(() => Carteiras(r => r.LancarManual(ana, new DateTime(2026, 12, 2, 9, 0, 0), null, -2m)));
        Assert.Equal(-2m, debito.Valor);
        Assert.Equal("Débito manual de 02/12/2026 09:00: Débito manual", debito.Detalhe);

        var debitoId = Carteiras(r => r.ObterExtrato(ana)).Lancamentos.Single(l => l.Valor == -2m).Id;
        var excluido = Uma(() => Carteiras(r => Assert.True(r.ExcluirManual(ana, debitoId))));
        Assert.Equal(AcaoAdmin.ExcluirLancamento, excluido.Acao);
        Assert.Equal("Ana Exemplo", excluido.Participante);
        Assert.Equal(-2m, excluido.Valor);
        Assert.Equal("Débito manual de 02/12/2026 09:00: Débito manual", excluido.Detalhe);
        Assert.Empty(Novas(() => Carteiras(r => Assert.False(r.ExcluirManual(ana, debitoId)))));

        var pago = Uma(() => Carteiras(r => r.LancarPremios("mega",
            new Dictionary<string, decimal> { ["Bruno Teste"] = 1.27m, ["Ana Exemplo"] = 2.55m }, null)));
        Assert.Equal(AcaoAdmin.LancarPremio, pago.Acao);
        Assert.Equal("mega", pago.ConcursoSlug);
        Assert.Null(pago.Participante);
        Assert.Equal(3.82m, pago.Valor);
        Assert.Equal($"Prêmio do concurso Concurso mega. 2 participantes: Ana Exemplo {Reais(2.55m)}; Bruno Teste {Reais(1.27m)}", pago.Detalhe);

        var desfeito = Uma(() => Carteiras(r => Assert.Equal(2, r.DesfazerPremios("mega"))));
        Assert.Equal(AcaoAdmin.DesfazerPremio, desfeito.Acao);
        Assert.Equal("mega", desfeito.ConcursoSlug);
        Assert.Equal(3.82m, desfeito.Valor);
        Assert.Equal($"2 lançamentos de prêmio retirados das carteiras: Ana Exemplo {Reais(2.55m)}; Bruno Teste {Reais(1.27m)}", desfeito.Detalhe);
        Assert.Null(Carteiras(r => r.ObterPagamentoPremio("mega")));
        Assert.Empty(Novas(() => Carteiras(r => Assert.Equal(0, r.DesfazerPremios("mega")))));
    }

    [Fact]
    public void Renomear_e_unificar_ficam_no_registro()
    {
        Concursos(r => r.Salvar(NovoConcurso("a")));
        Concursos(r => r.Salvar(NovoConcurso("b")));
        Concursos(r => r.ImportarPix("a", new[] { Pix("Ana Exemplo da Sil", 10m, 1) }));
        Concursos(r => r.ImportarPix("b", new[] { Pix("Ana Exemplo da Silva", 10m, 2) }));
        var cortado = Id("Ana Exemplo da Sil");
        var completo = Id("Ana Exemplo da Silva");

        // Só outras maiúsculas: o cadastro é o mesmo, mas o nome exibido muda.
        var renomeado = Uma(() => Participantes(r => r.Renomear(cortado, "ANA exemplo da sil")));
        Assert.Equal(AcaoAdmin.RenomearParticipante, renomeado.Acao);
        Assert.Null(renomeado.ConcursoSlug);
        Assert.Equal("ANA exemplo da sil", renomeado.Participante);
        Assert.Equal("Nome anterior: Ana Exemplo da Sil", renomeado.Detalhe);
        Assert.Equal(IpDoAdmin, renomeado.Ip);

        // O mesmo nome, ou o nome de outro participante: nada é gravado.
        Assert.Empty(Novas(() => Participantes(r => r.Renomear(cortado, "ANA exemplo da sil"))));
        Assert.Empty(Novas(() => Participantes(r => r.Renomear(cortado, "Ana Exemplo da Silva"))));

        var unificado = Uma(() => Participantes(r => r.Unificar(completo, new[] { cortado })));
        Assert.Equal(AcaoAdmin.UnificarParticipantes, unificado.Acao);
        Assert.Equal("Ana Exemplo da Silva", unificado.Participante);
        Assert.Equal("1 cadastro juntado a Ana Exemplo da Silva: ANA exemplo da sil. Passaram 1 aposta, 1 PIX e 2 lançamentos da carteira",
            unificado.Detalhe);
    }

    [Fact]
    public void Alteracao_recusada_nao_fica_no_registro()
    {
        Concursos(r => r.Salvar(NovoConcurso("mega")));
        Concursos(r => r.Salvar(NovoConcurso("outro")));
        Concursos(r => r.ImportarPix("mega", new[] { Pix("Ana Exemplo", 20m, 1) }));
        Concursos(r => r.ImportarPix("outro", new[] { Pix("Carla Modelo", 10m, 2) }));
        var ana = Id("Ana Exemplo");
        var carla = Id("Carla Modelo");
        Carteiras(r => r.LancarPremios("mega", new Dictionary<string, decimal> { ["Ana Exemplo"] = 50m }, null));
        Carteiras(r => r.LancarManual(carla, new DateTime(2026, 12, 1, 10, 0, 0), "Troco", 30m));
        var credito = Carteiras(r => r.ObterExtrato(carla)).Lancamentos.Single(l => l.Valor == 30m).Id;

        // O prêmio da Ana e o crédito da Carla usados como saldo em conta no outro concurso.
        Concursos(r => r.DefinirSaldosEmConta("outro", new Dictionary<int, decimal> { [ana] = 50m, [carla] = 30m }));
        var antes = Registro();

        // Prêmio pago: o rateio do concurso fica travado.
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.ImportarPix("mega", new[] { Pix("Bruno Teste", 10m, 3) })));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.SalvarParticipante("mega", "Davi Avulso", 6m)));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.RemoverParticipante("mega", "Ana Exemplo")));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.DefinirPremiosFaixa("mega", new Dictionary<int, decimal> { [6] = 1m })));
        Assert.Throws<InvalidOperationException>(() => Concursos(r => r.Excluir("mega")));
        Assert.Throws<InvalidOperationException>(() => Concursos(r =>
        {
            var concurso = NovoConcurso("mega");
            concurso.Premio = 1m;
            r.Salvar(concurso);
        }));
        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.LancarPremios("mega",
            new Dictionary<string, decimal> { ["Ana Exemplo"] = 50m }, null)));

        // Já usados: tirar o prêmio ou o crédito deixaria a carteira negativa.
        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.DesfazerPremios("mega")));
        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.ExcluirManual(carla, credito)));

        Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.LancarManual(ana, DateTime.Now, "Nada", 0m)));
        Assert.Throws<InvalidOperationException>(() => Participantes(r => r.Unificar(ana, new[] { carla })));
        Assert.Throws<ArgumentException>(() => Participantes(r => r.Renomear(ana, "   ")));

        Assert.Equal(antes.Select(a => a.Id), Registro().Select(a => a.Id));
        Assert.NotNull(Carteiras(r => r.ObterPagamentoPremio("mega")));
    }

    [Fact]
    public void Lista_filtra_por_concurso_pagina_e_mostra_os_concursos_excluidos()
    {
        Concursos(r => r.Salvar(NovoConcurso("a")));
        Concursos(r => r.Salvar(NovoConcurso("b")));
        Concursos(r => r.ImportarPix("a", new[] { Pix("Ana Exemplo", 20m, 1) }));
        Concursos(r => r.Excluir("b"));
        Carteiras(r => r.LancarManual(Id("Ana Exemplo"), new DateTime(2026, 12, 1, 10, 0, 0), "Troco", 5m));

        // Um concurso anterior ao registro: existe, mas sem alteração registrada.
        Concursos(r => r.Salvar(NovoConcurso("c")));
        using (var db = _banco.CriarContexto())
        {
            db.Alteracoes.Where(a => a.ConcursoSlug == "c").ExecuteDelete();
        }

        using var contexto = _banco.CriarContexto();
        var alteracoes = new AlteracaoRepository(contexto);

        var todas = alteracoes.Listar(null, 1, 50);
        Assert.Equal(5, todas.Total);
        Assert.Equal(1, todas.Paginas);
        Assert.Equal(new[] { AcaoAdmin.LancarManual, AcaoAdmin.ExcluirConcurso, AcaoAdmin.ImportarPix, AcaoAdmin.CriarConcurso, AcaoAdmin.CriarConcurso },
            todas.Itens.Select(i => i.Acao));
        Assert.Equal(new[] { false, false, true, false, true }, todas.Itens.Select(i => i.ConcursoExiste));
        Assert.All(todas.Itens, i => Assert.Equal(IpDoAdmin, i.Ip));
        Assert.Equal(todas.Itens[0].RegistradoEm.AddHours(-3), todas.Itens[0].NoBrasil);

        var deA = alteracoes.Listar("a", 1, 50);
        Assert.Equal(2, deA.Total);
        Assert.Equal(new[] { AcaoAdmin.ImportarPix, AcaoAdmin.CriarConcurso }, deA.Itens.Select(i => i.Acao));
        Assert.All(deA.Itens, i => Assert.Equal("Concurso a", i.ConcursoTitulo));

        var segunda = alteracoes.Listar(null, 2, 2);
        Assert.Equal(3, segunda.Paginas);
        Assert.Equal(new[] { AcaoAdmin.ImportarPix, AcaoAdmin.CriarConcurso }, segunda.Itens.Select(i => i.Acao));

        // Depois da última página, a última; antes da primeira, a primeira.
        var alem = alteracoes.Listar(null, 9, 2);
        Assert.Equal(3, alem.Pagina);
        Assert.Single(alem.Itens);
        Assert.Equal(1, alteracoes.Listar(null, -1, 2).Pagina);

        Assert.Equal(new[] { ("b", "Concurso b", false), ("a", "Concurso a", true) },
            alteracoes.Concursos().Select(c => (c.Id, c.Titulo, c.Existe)));
        Assert.Equal(new[] { "c", "b", "a" }, alteracoes.Concursos("c").Select(c => c.Id));
        Assert.Equal(new[] { "b", "a" }, alteracoes.Concursos("nao-existe").Select(c => c.Id));
        Assert.Empty(alteracoes.Listar("c", 1, 50).Itens);
    }

    // Apoio ------------------------------------------------------------------

    private T Concursos<T>(Func<ConcursoRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ConcursoRepository(db, Origem));
    }

    private void Concursos(Action<ConcursoRepository> acao) => Concursos(r => { acao(r); return 0; });

    private T Carteiras<T>(Func<CarteiraRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new CarteiraRepository(db, Origem));
    }

    private void Carteiras(Action<CarteiraRepository> acao) => Carteiras(r => { acao(r); return 0; });

    private T Participantes<T>(Func<ParticipanteRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ParticipanteRepository(db, Origem));
    }

    /// <summary>Todo o registro, da alteração mais antiga para a mais recente.</summary>
    private List<AlteracaoEntidade> Registro()
    {
        using var db = _banco.CriarContexto();
        return db.Alteracoes.AsNoTracking().OrderBy(a => a.Id).ToList();
    }

    /// <summary>O que a ação acrescentou ao registro.</summary>
    private List<AlteracaoEntidade> Novas(Action acao)
    {
        var ultimo = Registro().Select(a => a.Id).DefaultIfEmpty(0).Max();
        acao();
        return Registro().Where(a => a.Id > ultimo).ToList();
    }

    private AlteracaoEntidade Uma(Action acao) => Assert.Single(Novas(acao));

    private int Id(string nome) => Participantes(r => r.Listar()).Single(p => p.Nome == nome).Id;

    private static Concurso NovoConcurso(string id) => new()
    {
        Id = id,
        Titulo = "Concurso " + id,
        Loteria = TipoConcurso.MegaSena,
        NumeroConcurso = 2954,
        DataSorteio = new DateOnly(2026, 12, 31),
        ValorPorJogo = 6m
    };

    private static PixParaImportar Pix(string nome, decimal valor, int minuto) =>
        new(new DateTime(2026, 11, 27, 13, minuto, 0), $"27{minuto:0000}", "CRED PIX CHAVE", nome, nome, valor);

    private static MemoryStream Pdf(string texto) => new(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 " + texto));

    private static string Reais(decimal valor) => valor.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));
}

/// <summary>IP de quem fez a alteração, a partir da requisição.</summary>
public class OrigemAlteracaoTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8::1", "2001:db8::1")]
    public void Ip_da_requisicao(string remoto, string esperado)
    {
        var contexto = new DefaultHttpContext();
        contexto.Connection.RemoteIpAddress = IPAddress.Parse(remoto);

        Assert.Equal(esperado, new OrigemAlteracaoHttp(new HttpContextAccessor { HttpContext = contexto }).Ip);
    }

    [Fact]
    public void Fora_de_uma_requisicao_fica_sem_ip() =>
        Assert.Null(new OrigemAlteracaoHttp(new HttpContextAccessor()).Ip);
}
