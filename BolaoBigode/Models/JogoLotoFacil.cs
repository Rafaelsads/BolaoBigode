namespace BolaoBigode.Models
{
    public class JogoLotoFacil : JogosCaixa, IJogosCaixa
    {
        public JogoLotoFacil(IJogosCaixa jogo) : base()
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = jogo.QuantidadeDezenasJogoMinimoNumerosEscolher;
            QuantidadeDezenasRepetidasSemPremio = jogo.QuantidadeDezenasRepetidasSemPremio;
            DezenaMaximaPossivel = jogo.DezenaMaximaPossivel;
            RandNumeroAleadorioDe = jogo.RandNumeroAleadorioDe;
            RandNumeroAleadorioAte = jogo.RandNumeroAleadorioAte;
            NumerosIgnorarJogo = jogo.NumerosIgnorarJogo;
            NumerosIgnorarJogoView = jogo.NumerosIgnorarJogoView;
            NumerosUsarNoJogo = jogo.NumerosUsarNoJogo;
            NumerosUsarNoJogoView = jogo.NumerosUsarNoJogoView;
            TipoConcurso = jogo.TipoConcurso;

            QuantidadeDezenasJogoMinimoNumerosEscolher = 15;
            QuantidadeDezenasRepetidasSemPremio = 4;
            DezenaMaximaPossivel = 25;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 20;
            TotalEmSequenciaMaxima = 8;
        }
    }

}
