namespace BolaoBigode.Models
{
    public class JogoTimeMania : JogosCaixa, IJogosCaixa
    {
        public JogoTimeMania() : base()
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 10;
            QuantidadeDezenasRepetidasSemPremio = 5;            
            DezenaMaximaPossivel = 80;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 80;
        }
        public JogoTimeMania(IJogosCaixa jogo) : base()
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
        }
    }

}
