using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public class JogoMegaSena : JogosCaixa, IJogosCaixa
    {
        public JogoMegaSena() : base()
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 6;
            QuantidadeDezenasRepetidasSemPremio = 4;
            DezenaMaximaPossivel = 59;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 59;
        }
        public JogoMegaSena(IJogosCaixa jogo) : base()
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
