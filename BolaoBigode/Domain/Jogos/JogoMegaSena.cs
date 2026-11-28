
namespace BolaoBigode.Domain.Jogos
{
    public class JogoMegaSena : JogosCaixa
    {
        public JogoMegaSena(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 6;
            QuantidadeDezenasSorteadasEmConcurso = 6;
            QuantidadeDezenasRepetidasSemPremio = 3;
            DezenaMaximaPossivel = 60;
            RandNumeroAleatorioDe = 1;
            RandNumeroAleatorioAte = 60;
            TotalEmSequenciaMaxima = 1;
        }
    }
}
