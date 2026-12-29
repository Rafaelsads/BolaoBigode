using System;
using System.Collections.Generic;
using System.Linq;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Bolao;
using BolaoVille.Services.Conferencia;
using Microsoft.Extensions.Options;

namespace BolaoVille.Tests;

public class BolaoTests
{
    [Fact]
    public void Calcula_divisao_do_premio_igual_a_planilha()
    {
        // Valores do PDF "Mega sena 24-2026": R$ 30 de R$ 1.020 → 2,50% → R$ 5.750.000.
        var concurso = new Concurso
        {
            Premio = 230_000_000m,
            ApostasEfetivadas = 170,
            ValorPorJogo = 6m,
            Participantes = new List<ParticipanteConcurso>
            {
                new() { Nome = "A", ValorApostado = 30m },
                new() { Nome = "B", ValorApostado = 990m }
            }
        };

        var participante = concurso.Participantes[0];

        Assert.Equal(1020m, concurso.TotalArrecadado);
        Assert.Equal(1020m, concurso.TotalAplicado);
        Assert.Equal(0m, concurso.ARealizar);
        Assert.Equal(85m, concurso.PercentualParticipantes);
        Assert.Equal(2.5m, Math.Round(concurso.PercentualRelativo(participante), 2));
        Assert.Equal(5_750_000m, Math.Round(concurso.PremioEstimado(participante), 2));
        Assert.Equal(11_500_000m, concurso.PremioAdministrador);
        Assert.Equal(23_000_000m, concurso.PremioReserva);
        Assert.Equal(concurso.PremioParticipantes, Math.Round(concurso.Participantes.Sum(concurso.PremioEstimado), 2));
    }

    [Fact]
    public void Margem_e_o_excedente_de_jogos_pago_alem_do_arrecadado_e_entra_no_rateio()
    {
        // R$ 1.000 em jogos e só R$ 900 recebidos: R$ 100 de margem.
        var concurso = new Concurso
        {
            Premio = 1_000_000m,
            ApostasEfetivadas = 200,
            ValorPorJogo = 5m,
            Participantes = new List<ParticipanteConcurso>
            {
                new() { Nome = "A", ValorApostado = 90m },
                new() { Nome = "B", ValorApostado = 810m }
            }
        };

        Assert.Equal(100m, concurso.Margem);
        Assert.Equal(0m, concurso.ARealizar);
        Assert.Equal(1000m, concurso.BaseRateio);
        Assert.Equal(7.65m, concurso.PercentualRelativo(concurso.Participantes[0]));     // 90 × 85% ÷ 1.000
        Assert.Equal(8.5m, concurso.PercentualMargem);                                   // 100 × 85% ÷ 1.000
        Assert.Equal(85_000m, concurso.PremioMargem);
        Assert.Equal(85m, concurso.Participantes.Sum(concurso.PercentualRelativo) + concurso.PercentualMargem);

        // Chega mais um PIX de R$ 60: a margem cai para R$ 40.
        concurso.Participantes.Add(new ParticipanteConcurso { Nome = "C", ValorApostado = 60m });
        Assert.Equal(40m, concurso.Margem);
        Assert.Equal(85m, concurso.Participantes.Sum(concurso.PercentualRelativo) + concurso.PercentualMargem);
    }

    [Fact]
    public void Margem_assumida_pelo_administrador_vira_aposta_comum_no_premio_e_no_fundo()
    {
        var concurso = new Concurso
        {
            Premio = 10_000m, ValorPorJogo = 5m, ApostasEfetivadas = 100,
            Participantes = { new ParticipanteConcurso { Nome = "Ana", ValorApostado = 400m } }
        };

        Assert.Equal(100m, concurso.Margem);
        Assert.Equal("Margem (disponível)", concurso.NomeMargem);
        var parteDaAna = concurso.PartesDoPremio(10_000m)[0].Valor;

        concurso.Participantes.Add(new ParticipanteConcurso { Nome = "Caio Admin", ValorApostado = 100m, Administrador = true });

        // A margem zera, a parte da Ana no prêmio não muda e o Adm entra no fundo como os demais.
        Assert.Equal(0m, concurso.Margem);
        Assert.Equal(new[] { parteDaAna, 1_700m }, concurso.PartesDoPremio(10_000m).Select(p => p.Valor));
        Assert.Equal(new[] { 800m, 200m }, ConcursoService.CalcularReserva(concurso, 1_000m).Select(p => p.Valor));
    }

    [Fact]
    public void Dinheiro_recebido_alem_dos_jogos_fica_a_realizar_sem_margem()
    {
        var concurso = new Concurso
        {
            ApostasEfetivadas = 10,
            ValorPorJogo = 6m,
            Participantes = new List<ParticipanteConcurso> { new() { Nome = "A", ValorApostado = 100m } }
        };

        Assert.Equal(0m, concurso.Margem);
        Assert.Equal(40m, concurso.ARealizar);
        Assert.Equal(100m, concurso.BaseRateio);
        Assert.Equal(85m, concurso.PercentualRelativo(concurso.Participantes[0]));
    }

    [Fact]
    public void Percentual_de_cada_um_e_proporcional_ao_valor_apostado()
    {
        // Centavos, como os valores que sobram de um prêmio e voltam a ser apostados.
        var concurso = new Concurso
        {
            ApostasEfetivadas = 0,
            Participantes = new List<ParticipanteConcurso>
            {
                new() { Nome = "Rossi", ValorApostado = 25.76m },
                new() { Nome = "Jaco", ValorApostado = 2.86m },
                new() { Nome = "Ana", ValorApostado = 10m }
            }
        };

        Assert.Equal(38.62m, concurso.TotalArrecadado);
        Assert.Equal(25.76m, concurso.Participantes[0].ValorApostado);
        Assert.Equal(Math.Round(25.76m * 85m / 38.62m, 6), Math.Round(concurso.PercentualRelativo(concurso.Participantes[0]), 6));
        Assert.True(concurso.PercentualRelativo(concurso.Participantes[1]) > 0);
        Assert.Equal(85m, Math.Round(concurso.Participantes.Sum(concurso.PercentualRelativo), 10));
    }

    [Fact]
    public void Premio_dos_participantes_e_dividido_em_centavos_sem_sobra()
    {
        var anterior = new Concurso
        {
            Titulo = "Anterior",
            Situacao = SituacaoConcurso.Encerrado,
            Premio = 100m,
            Participantes = new List<ParticipanteConcurso>
            {
                new() { Nome = "Bruno", ValorApostado = 10m },
                new() { Nome = "Ana", ValorApostado = 20m }
            }
        };

        var saldos = ConcursoService.CalcularPremios(anterior);

        // 85% de R$ 100 dividido 1/3 e 2/3: 28,333... e 56,666...; o centavo
        // que sobra vai para a maior fração (Ana), e a soma é exatamente R$ 85.
        Assert.Equal(new[] { "Ana", "Bruno" }, saldos.Select(s => s.Nome));
        Assert.Equal(56.67m, saldos[0].Valor);
        Assert.Equal(28.33m, saldos[1].Valor);
        Assert.Equal(anterior.PremioParticipantes, saldos.Sum(s => s.Valor));
    }

    [Fact]
    public void Saldos_so_de_concurso_encerrado_e_com_premio()
    {
        var aberto = new Concurso { Titulo = "Aberto", Situacao = SituacaoConcurso.Apostado, Premio = 100m };
        var semPremio = new Concurso { Titulo = "Sem prêmio", Situacao = SituacaoConcurso.Encerrado, Premio = 0m };

        Assert.Throws<InvalidOperationException>(() => ConcursoService.CalcularPremios(aberto));
        Assert.Throws<InvalidOperationException>(() => ConcursoService.CalcularPremios(semPremio));
    }

    [Theory]
    [InlineData("Mega-Sena 24/2026", "mega-sena-24-2026")]
    [InlineData("Dupla Sena de Páscoa", "dupla-sena-de-pascoa")]
    [InlineData("!!!", "concurso")]
    public void Cria_identificador_legivel(string titulo, string esperado)
    {
        Assert.Equal(esperado, ConcursoService.CriarId(titulo, Array.Empty<string>()));
    }

    [Fact]
    public void Identificador_repetido_recebe_sufixo()
    {
        Assert.Equal("mega-2", ConcursoService.CriarId("Mega", new[] { "mega" }));
    }

    [Fact]
    public void Le_jogos_normalizando_ordem_e_formato()
    {
        var jogos = ConcursoService.LerJogos(TipoConcurso.MegaSena, "60, 1,30,2,3,4\n|5,6,7,8,9,10|");

        Assert.Equal(new[] { "1,2,3,4,30,60", "5,6,7,8,9,10" }, jogos);
    }

    [Theory]
    [InlineData("1,2,3")]
    [InlineData("1,2,3,4,5,61")]
    [InlineData("1,2,3,4,5,x")]
    public void Jogos_invalidos_geram_mensagem_de_negocio(string texto)
    {
        Assert.Throws<InvalidOperationException>(() => ConcursoService.LerJogos(TipoConcurso.MegaSena, texto));
    }

    [Fact]
    public void Confere_jogos_do_concurso_quando_ha_resultado()
    {
        var servico = new ConcursoService(new ConferenciaService(Options.Create(new PremiacaoOptions())));
        var concurso = new Concurso
        {
            Loteria = TipoConcurso.MegaSena,
            Resultado = "1,2,3,4,5,6",
            Jogos = new List<string> { "1,2,3,4,10,20", "30,31,32,33,34,35" }
        };

        var (conferencia, erro) = servico.Conferir(concurso);

        Assert.Null(erro);
        Assert.Single(conferencia.Premiados);
    }

    [Theory]
    [InlineData(600_000_000, "1,2,3,4,70", false)]   // ainda o prêmio estimado da Caixa
    [InlineData(1_200, "1,2,3,4,70", true)]          // o total ganho pelos jogos
    [InlineData(840, "1,2,3,4,70", true)]            // líquido do imposto de renda
    [InlineData(1_200, "1,60,61,62,63", false)]      // nenhum jogo premiado
    public void Pagamento_do_premio_nas_carteiras_respeita_a_conferencia(decimal premio, string jogo, bool pode)
    {
        var servico = new ConcursoService(new ConferenciaService(Options.Create(new PremiacaoOptions())));
        var concurso = new Concurso
        {
            Loteria = TipoConcurso.Quina,
            Situacao = SituacaoConcurso.Encerrado,
            Resultado = "1,2,3,4,5",
            Premio = premio,
            PremiosFaixa = new Dictionary<int, decimal> { [2] = 4m, [3] = 60m, [4] = 1_200m, [5] = 9_000_000m },
            Jogos = new List<string> { jogo }
        };

        var impedimento = ConcursoService.ImpedimentoPagamentoPremio(concurso, servico.Conferir(concurso).Conferencia);

        Assert.Equal(pode, impedimento == null);
    }

    [Fact]
    public void Sem_conferencia_o_pagamento_do_premio_usa_o_valor_informado()
    {
        var concurso = new Concurso { Situacao = SituacaoConcurso.Encerrado, Premio = 500m };

        Assert.Null(ConcursoService.ImpedimentoPagamentoPremio(concurso, null));
    }

    [Fact]
    public void Com_premios_por_faixa_o_premio_do_concurso_nao_vale_como_faixa_principal()
    {
        var servico = new ConcursoService(new ConferenciaService(Options.Create(new PremiacaoOptions())));
        var concurso = new Concurso
        {
            Loteria = TipoConcurso.Quina,
            Resultado = "1,2,3,4,5",
            Premio = 1_264m,   // total ganho gravado no concurso
            PremiosFaixa = new Dictionary<int, decimal> { [2] = 4m, [3] = 60m, [4] = 1_200m },
            Jogos = new List<string> { "1,2,3,4,5", "1,2,3,4,70" }
        };

        var (conferencia, erro) = servico.Conferir(concurso);

        Assert.Null(erro);
        Assert.Null(conferencia.ResumoFaixas.Single(f => f.Acertos == 5).ValorUnitario);
        Assert.Equal(1_200m, conferencia.TotalPremio);
        Assert.True(conferencia.PossuiValoresIndefinidos);
    }

    [Fact]
    public void Sem_resultado_nao_confere()
    {
        var servico = new ConcursoService(new ConferenciaService(Options.Create(new PremiacaoOptions())));

        var (conferencia, erro) = servico.Conferir(new Concurso { Jogos = new List<string> { "1,2,3,4,5,6" } });

        Assert.Null(conferencia);
        Assert.Null(erro);
    }
}
