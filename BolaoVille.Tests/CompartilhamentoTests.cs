using System;
using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Loterias;
using BolaoVille.ViewModels;

namespace BolaoVille.Tests;

/// <summary>Botão "Compartilhar no WhatsApp": a mensagem com o resumo do concurso e o link da planilha.</summary>
public class CompartilhamentoTests
{
    [Fact]
    public void Mensagem_tem_o_resumo_e_o_link_da_planilha_sem_nomes()
    {
        var concurso = new Concurso
        {
            Id = "mega-da-virada",
            Titulo = "Mega da Virada",
            Loteria = TipoConcurso.MegaSena,
            DataSorteio = new DateOnly(2026, 12, 31),
            Premio = 600_000_000m,
            Participantes =
            {
                new ParticipanteConcurso { Nome = "Ana Exemplo", Apostado = 12m, SaldoEmConta = 2m },
                new ParticipanteConcurso { Nome = "Bruno Teste", Apostado = 6m }
            }
        };

        var mensagem = Compartilhamento.Mensagem(concurso, "https://exemplo/planilha/mega-da-virada").Replace('\u00A0', ' ');

        Assert.Equal(
            "*Mega da Virada* (Mega-Sena, sorteio em 31/12/2026)\n" +
            "2 participante(s) · R$ 20,00 arrecadado · prêmio R$ 600.000.000,00\n" +
            "Planilha: https://exemplo/planilha/mega-da-virada",
            mensagem);
        Assert.DoesNotContain("Ana", mensagem);
        Assert.DoesNotContain("Bruno", mensagem);
    }

    [Fact]
    public void Sem_data_do_sorteio_fica_so_a_modalidade()
    {
        var concurso = new Concurso { Titulo = "Quina Teste", Loteria = TipoConcurso.Quina };

        Assert.StartsWith("*Quina Teste* (Quina)\n", Compartilhamento.Mensagem(concurso, "https://exemplo/planilha/quina-teste"));
    }

    [Fact]
    public void Link_do_whatsapp_leva_a_mensagem_codificada()
    {
        Assert.Equal(
            "https://wa.me/?text=Linha%201%0ALinha%202%3A%20https%3A%2F%2Fexemplo%2Fplanilha",
            Compartilhamento.WhatsApp("Linha 1\nLinha 2: https://exemplo/planilha"));
    }
}
