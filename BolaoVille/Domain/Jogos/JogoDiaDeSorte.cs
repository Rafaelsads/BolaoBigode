using BolaoVille.Domain.Loterias;

namespace BolaoVille.Domain.Jogos
{
    public class JogoDiaDeSorte : JogosCaixa
    {
        public JogoDiaDeSorte(IJogosCaixa jogo) : base(jogo, TipoConcurso.DiaDeSorte)
        {
            QuantidadeDezenasJogoMaximoNumerosEscolher = 7;
            QuantidadeDezenasRepetidasSemPremio = 4;
            TotalEmSequenciaMaxima = 3;
        }
    }
}
