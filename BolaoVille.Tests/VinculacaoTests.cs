using BolaoVille.Domain.Bolao;

namespace BolaoVille.Tests;

/// <summary>Regra única de quando um concurso aceita vincular participantes com o saldo da carteira.</summary>
public class VinculacaoTests
{
    [Theory]
    [InlineData(true, false, SituacaoConcurso.Arrecadando, BloqueioVinculacao.Nenhum)]
    [InlineData(true, false, SituacaoConcurso.Apostado, BloqueioVinculacao.Nenhum)]
    [InlineData(true, false, SituacaoConcurso.Encerrado, BloqueioVinculacao.Encerrado)]
    [InlineData(false, false, SituacaoConcurso.Arrecadando, BloqueioVinculacao.AnteriorACarteira)]
    [InlineData(false, true, SituacaoConcurso.Encerrado, BloqueioVinculacao.AnteriorACarteira)]
    // Prêmio pago vem antes de encerrado: os valores também não podem mais ser corrigidos.
    [InlineData(true, true, SituacaoConcurso.Encerrado, BloqueioVinculacao.PremioPago)]
    public void Concurso_aceita_vinculacao_so_na_carteira_antes_do_sorteio_e_sem_premio_pago(
        bool lancaNaCarteira, bool premioPago, SituacaoConcurso situacao, BloqueioVinculacao esperado)
    {
        var concurso = new Concurso { LancaNaCarteira = lancaNaCarteira, Situacao = situacao };

        Assert.Equal(esperado, concurso.Vinculacao(premioPago));
        Assert.Equal(esperado, Concurso.Vinculacao(lancaNaCarteira, premioPago, situacao));
    }
}
