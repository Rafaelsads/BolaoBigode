using System;
using System.Collections.Generic;
using System.Linq;
using BolaoVille.Data;
using BolaoVille.Domain.Auditoria;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Carteiras;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using Microsoft.EntityFrameworkCore;

namespace BolaoVille.Tests;

/// <summary>
/// Cláusulas 7 e 14 do contrato: depois do prazo para reclamações, o saldo do
/// fundo de reserva vai todo para os participantes, na proporção do valor
/// apostado. O fundo não é do Administrador: a margem só entra depois de assumida por um participante.
/// </summary>
public class FundoReservaTests
{
    /// <summary>Ana com R$ 300 e Bruno com R$ 100; R$ 500 em jogos: R$ 100 de margem, base do rateio de R$ 500.</summary>
    private static Concurso Encerrado(DateOnly? sorteio = null) => new()
    {
        Titulo = "Quina de Outubro",
        Situacao = SituacaoConcurso.Encerrado,
        DataSorteio = sorteio ?? new DateOnly(2026, 10, 1),
        Premio = 10_000m,
        ValorPorJogo = 5m,
        ApostasEfetivadas = 100,
        Participantes =
        {
            new ParticipanteConcurso { Nome = "Bruno Teste", ValorApostado = 100m },
            new ParticipanteConcurso { Nome = "Ana Exemplo", ValorApostado = 300m }
        }
    };

    [Fact]
    public void Reserva_vai_toda_para_os_participantes_pelo_valor_apostado_sem_a_margem()
    {
        var concurso = Encerrado();

        Assert.Equal(100m, concurso.Margem);
        Assert.Equal(1_000m, ConcursoService.FundoReserva(concurso));

        var partes = ConcursoService.CalcularReserva(concurso, 900m);

        // R$ 300 e R$ 100 de R$ 400 apostados: 3/4 e 1/4 do saldo, nada para a margem.
        Assert.Equal(new[] { ("Ana Exemplo", 675m), ("Bruno Teste", 225m) }, partes.Select(p => (p.Nome, p.Valor)));
        Assert.Equal(900m, partes.Sum(p => p.Valor));
    }

    [Fact]
    public void Centavos_da_reserva_tambem_vao_para_os_participantes()
    {
        var concurso = Encerrado();
        concurso.Premio = 1_234.57m;

        Assert.Equal(123.45m, ConcursoService.FundoReserva(concurso));

        var partes = ConcursoService.CalcularReserva(concurso, 100.01m);

        // 75,0075 e 25,0025: o centavo que sobra vai para a maior fração (Ana).
        Assert.Equal(new[] { 75.01m, 25.00m }, partes.Select(p => p.Valor));
        Assert.Equal(100.01m, partes.Sum(p => p.Valor));
        Assert.Empty(ConcursoService.CalcularReserva(concurso, 0m));
        Assert.Empty(ConcursoService.CalcularReserva(new Concurso(), 100m));
    }

    [Fact]
    public void Reserva_so_e_distribuida_com_o_premio_pago_e_depois_do_prazo_para_reclamacoes()
    {
        var concurso = Encerrado(new DateOnly(2026, 12, 1));

        Assert.Equal("Lance antes o pagamento do prêmio nas carteiras: o fundo de reserva é distribuído depois dele.",
            ConcursoService.ImpedimentoDistribuicaoReserva(concurso, premioPago: false, new DateOnly(2027, 2, 1)));
        Assert.Equal("O fundo de reserva pode ser distribuído a partir de 01/01/2027, depois do prazo para reclamações, que vai até 31/12/2026 (cláusula 14).",
            ConcursoService.ImpedimentoDistribuicaoReserva(concurso, premioPago: true, new DateOnly(2026, 12, 31)));
        Assert.Null(ConcursoService.ImpedimentoDistribuicaoReserva(concurso, premioPago: true, new DateOnly(2027, 1, 1)));

        concurso.DataSorteio = null;
        Assert.StartsWith("Informe a data do sorteio", ConcursoService.ImpedimentoDistribuicaoReserva(concurso, true, new DateOnly(2027, 1, 1)));

        concurso.Situacao = SituacaoConcurso.Apostado;
        Assert.StartsWith("O fundo de reserva só é distribuído depois que o concurso é encerrado", ConcursoService.ImpedimentoDistribuicaoReserva(concurso, true, new DateOnly(2027, 1, 1)));

        var semFundo = Encerrado();
        semFundo.PercentualReserva = 0m;
        Assert.StartsWith("Este concurso não tem fundo de reserva", ConcursoService.ImpedimentoDistribuicaoReserva(semFundo, true, new DateOnly(2027, 1, 1)));
    }
}

/// <summary>Distribuição do fundo de reserva nas carteiras, com o desfazer protegido.</summary>
[Collection(BancoCollection.Nome)]
[Trait("Categoria", "Integracao")]
public class FundoReservaRepositorioTests
{
    private const string Id = "quina-de-outubro";

    private readonly PostgresFixture _banco;

    public FundoReservaRepositorioTests(PostgresFixture banco)
    {
        _banco = banco;
        _banco.Limpar();
    }

    private T Concursos<T>(Func<ConcursoRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new ConcursoRepository(db));
    }

    private T Carteiras<T>(Func<CarteiraRepository, T> acao)
    {
        using var db = _banco.CriarContexto();
        return acao(new CarteiraRepository(db));
    }

    private static PixParaImportar Pix(string nome, decimal valor, int minuto) =>
        new(new DateTime(2026, 9, 27, 13, minuto, 0), $"27{minuto:0000}", "CRED PIX CHAVE", nome, nome, valor);

    /// <summary>Concurso encerrado com prêmio de R$ 10.000: Ana R$ 300, Bruno R$ 100 e R$ 100 de margem.</summary>
    private Concurso EncerradoComPremio(bool pagarPremio = true)
    {
        Concursos(r => { r.Salvar(new Concurso
        {
            Id = Id,
            Titulo = "Quina de Outubro",
            Loteria = TipoConcurso.Quina,
            DataSorteio = new DateOnly(2026, 10, 1),
            Situacao = SituacaoConcurso.Arrecadando,
            ValorPorJogo = 5m
        }); return 0; });
        _banco.Entrar(Id, Pix("Ana Exemplo", 300m, 1), Pix("Bruno Teste", 100m, 2));

        var concurso = Concursos(r => r.Obter(Id));
        concurso.Situacao = SituacaoConcurso.Encerrado;
        concurso.Premio = 10_000m;
        concurso.ApostasEfetivadas = 100;
        Concursos(r => { r.Salvar(concurso); return 0; });
        concurso = Concursos(r => r.Obter(Id));

        if (pagarPremio)
        {
            Carteiras(r => r.LancarPremios(Id, ConcursoService.CalcularPremios(concurso).ToDictionary(p => p.Nome, p => p.Valor), null));
        }

        return concurso;
    }

    private DistribuicaoReserva Distribuir(Concurso concurso, decimal despesas, string descricao)
    {
        var fundo = ConcursoService.FundoReserva(concurso);
        var partes = ConcursoService.CalcularReserva(concurso, fundo - despesas);
        return Carteiras(r => r.DistribuirReserva(Id, partes.ToDictionary(p => p.Nome, p => p.Valor), fundo, despesas, descricao));
    }

    private decimal Saldo(string nome) => Carteiras(r => r.ListarSaldos()).Single(s => s.Nome == nome).Saldo;

    private AlteracaoEntidade[] Registros(AcaoAdmin acao)
    {
        using var db = _banco.CriarContexto();
        return db.Alteracoes.AsNoTracking().Where(a => a.Acao == acao).OrderBy(a => a.Id).ToArray();
    }

    [Fact]
    public void Distribuir_credita_a_parte_de_cada_um_e_fica_no_registro_com_as_despesas()
    {
        var concurso = EncerradoComPremio();
        var anaAntes = Saldo("Ana Exemplo");
        var brunoAntes = Saldo("Bruno Teste");

        var distribuicao = Distribuir(concurso, 100m, "Honorários do contador");

        Assert.Equal(2, distribuicao.Participantes);
        Assert.Equal(900m, distribuicao.Total);
        Assert.Equal(675m, Saldo("Ana Exemplo") - anaAntes);
        Assert.Equal(225m, Saldo("Bruno Teste") - brunoAntes);
        Assert.Equal(distribuicao, Carteiras(r => r.ObterDistribuicaoReserva(Id)));

        var ana = Carteiras(r => r.ListarSaldos()).Single(s => s.Nome == "Ana Exemplo").ParticipanteId;
        var credito = Carteiras(r => r.ObterExtrato(ana)).Lancamentos.Single(l => l.Tipo == TipoLancamento.ReservaConcurso);
        Assert.Equal("Fundo de reserva do concurso Quina de Outubro", credito.Descricao);
        Assert.Equal(Id, credito.ConcursoId);
        Assert.True(credito.Reserva);
        Assert.False(credito.Manual);

        var registro = Registros(AcaoAdmin.DistribuirReserva).Single();
        Assert.Equal(900m, registro.Valor);
        Assert.Equal(Id, registro.ConcursoSlug);
        Assert.Equal("Fundo de R$ 1.000,00, despesas de R$ 100,00 (Honorários do contador). 2 participantes: Ana Exemplo R$ 675,00; " +
            "Bruno Teste R$ 225,00",
            registro.Detalhe!.Replace('\u00a0', ' '));
    }

    [Fact]
    public void Distribuir_de_novo_ou_sem_o_premio_pago_e_recusado()
    {
        var concurso = EncerradoComPremio(pagarPremio: false);

        var semPremio = Assert.Throws<InvalidOperationException>(() => Distribuir(concurso, 0m, null));
        Assert.Contains("ainda não foi lançado nas carteiras", semPremio.Message);

        Carteiras(r => r.LancarPremios(Id, ConcursoService.CalcularPremios(concurso).ToDictionary(p => p.Nome, p => p.Valor), null));
        Distribuir(concurso, 0m, null);

        var deNovo = Assert.Throws<InvalidOperationException>(() => Distribuir(concurso, 0m, null));
        Assert.Contains("já foi distribuído", deNovo.Message);
        Assert.Single(Registros(AcaoAdmin.DistribuirReserva));
        Assert.Equal("Fundo de R$ 1.000,00, sem despesas. 2 participantes: Ana Exemplo R$ 750,00; Bruno Teste R$ 250,00",
            Registros(AcaoAdmin.DistribuirReserva).Single().Detalhe!.Replace('\u00a0', ' '));
    }

    [Fact]
    public void Distribuir_menos_que_o_saldo_do_fundo_e_recusado()
    {
        EncerradoComPremio();

        // R$ 100 ficariam sem dono: o fundo não é do Administrador.
        var erro = Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.DistribuirReserva(Id,
            new Dictionary<string, decimal> { ["Ana Exemplo"] = 600m, ["Bruno Teste"] = 200m }, 1_000m, 100m, "Imposto")));

        Assert.Contains("não usa todo o saldo do fundo de reserva", erro.Message);
        Assert.Null(Carteiras(r => r.ObterDistribuicaoReserva(Id)));
        Assert.Empty(Registros(AcaoAdmin.DistribuirReserva));
    }

    [Fact]
    public void Distribuir_mais_que_o_saldo_do_fundo_e_recusado()
    {
        EncerradoComPremio();

        var erro = Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.DistribuirReserva(Id,
            new Dictionary<string, decimal> { ["Ana Exemplo"] = 600m, ["Bruno Teste"] = 300m }, 1_000m, 200m, "Imposto")));

        Assert.Contains("passa do saldo do fundo de reserva", erro.Message);
        Assert.Null(Carteiras(r => r.ObterDistribuicaoReserva(Id)));
        Assert.Empty(Registros(AcaoAdmin.DistribuirReserva));
    }

    [Fact]
    public void Desfazer_o_premio_exige_desfazer_antes_a_reserva()
    {
        var concurso = EncerradoComPremio();
        Distribuir(concurso, 0m, null);

        var erro = Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.DesfazerPremios(Id)));
        Assert.Contains("Desfaça antes a distribuição do fundo de reserva", erro.Message);
        Assert.NotNull(Carteiras(r => r.ObterPagamentoPremio(Id)));

        Assert.Equal(2, Carteiras(r => r.DesfazerReserva(Id)));
        Assert.Null(Carteiras(r => r.ObterDistribuicaoReserva(Id)));
        Assert.Equal("2 lançamentos de fundo de reserva retirados das carteiras: Ana Exemplo R$ 750,00; Bruno Teste R$ 250,00",
            Registros(AcaoAdmin.DesfazerReserva).Single().Detalhe!.Replace('\u00a0', ' '));

        Assert.Equal(2, Carteiras(r => r.DesfazerPremios(Id)));
        Assert.Equal(0, Carteiras(r => r.DesfazerReserva(Id)));
    }

    [Fact]
    public void Desfazer_a_reserva_ja_usada_e_recusado()
    {
        var concurso = EncerradoComPremio();
        Distribuir(concurso, 0m, null);

        // Bruno gastou quase todo o prêmio e o fundo (R$ 1.700 + R$ 250): tirar o fundo deixaria a carteira negativa.
        var bruno = Carteiras(r => r.ListarSaldos()).Single(s => s.Nome == "Bruno Teste").ParticipanteId;
        Carteiras(r => { r.LancarManual(bruno, new DateTime(2026, 11, 20, 10, 0, 0), "Saque", -1_850m); return 0; });

        var erro = Assert.Throws<InvalidOperationException>(() => Carteiras(r => r.DesfazerReserva(Id)));

        Assert.Contains("O fundo de reserva já foi usado por Bruno Teste", erro.Message);
        Assert.NotNull(Carteiras(r => r.ObterDistribuicaoReserva(Id)));
        Assert.Empty(Registros(AcaoAdmin.DesfazerReserva));
    }
}
