using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public class JogoDuplaSena : JogosCaixa, IJogosCaixa
    {
        public JogoDuplaSena() : base()
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 6;
            QuantidadeDezenasRepetidasSemPremio = 3;
            IntervaloScriptExecucao = 300;
            DezenaMaximaPossivel = 50;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 50;
        }
        public JogoDuplaSena(IJogosCaixa jogo) : base()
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
