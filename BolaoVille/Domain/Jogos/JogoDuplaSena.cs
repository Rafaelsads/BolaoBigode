using BolaoVille.Domain.Loterias;

namespace BolaoVille.Domain.Jogos
{
    public class JogoDuplaSena : JogosCaixa
    {
        public JogoDuplaSena(IJogosCaixa jogo) : base(jogo, TipoConcurso.DuplaSena)
        {
            QuantidadeDezenasRepetidasSemPremio = 3;
            IntervaloScriptExecucao = 300;
            TotalEmSequenciaMaxima = 2;
        }
    }
}
