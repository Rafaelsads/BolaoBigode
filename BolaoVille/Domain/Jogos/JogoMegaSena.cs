using BolaoVille.Domain.Loterias;

namespace BolaoVille.Domain.Jogos
{
    public class JogoMegaSena : JogosCaixa
    {
        public JogoMegaSena(IJogosCaixa jogo) : base(jogo, TipoConcurso.MegaSena)
        {
            QuantidadeDezenasRepetidasSemPremio = 3;
            TotalEmSequenciaMaxima = 1;
        }
    }
}
