using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public class JogoDiaDeSorte : JogosCaixa, IJogosCaixa
    {
        public JogoDiaDeSorte(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 7;
            QuantidadeDezenasRepetidasSemPremio = 3;
            DezenaMaximaPossivel = 31;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 31;
            TotalEmSequenciaMaxima = 3;
        }


    }

}
