namespace BolaoBigode.Models
{
    public class JogoTimeMania : JogosCaixa, IJogosCaixa
    {
        public JogoTimeMania(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 10;
            QuantidadeDezenasSorteadasEmConcurso = 7;
            QuantidadeDezenasRepetidasSemPremio = 5;
            DezenaMaximaPossivel = 80;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 80;
            TotalEmSequenciaMaxima = 4;
            DiferencaMaximaParImpar = 1;
            DezenaMinimaPossivel = 1;
        }
    }

}
