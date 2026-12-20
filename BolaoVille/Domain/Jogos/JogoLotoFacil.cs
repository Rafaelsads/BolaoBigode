using BolaoVille.Domain.Loterias;

namespace BolaoVille.Domain.Jogos
{
    public class JogoLotoFacil : JogosCaixa
    {
        public JogoLotoFacil(IJogosCaixa jogo) : base(jogo, TipoConcurso.LotoFacil)
        {
            QuantidadeDezenasJogoMaximoNumerosEscolher = 16;

            // COMO 14 é o prêmio relevante para não existir jogos repetidos, então excluí só os de 14 repetidos.
            QuantidadeDezenasRepetidasSemPremio = 12;
            //TotalEmSequenciaMaxima = 7;
        }
    }
}
