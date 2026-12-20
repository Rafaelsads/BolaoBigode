using BolaoVille.Domain.Loterias;

namespace BolaoVille.Domain.Jogos
{
    public class JogoTimeMania : JogosCaixa
    {
        public JogoTimeMania(IJogosCaixa jogo) : base(jogo, TipoConcurso.TimeMania)
        {
            QuantidadeDezenasRepetidasSemPremio = 5;
            TotalEmSequenciaMaxima = 4;
        }
    }
}
