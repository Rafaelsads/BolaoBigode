using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public class JogoMegaSena : JogosCaixa, IJogosCaixa
    {
        public JogoMegaSena(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 6;
            QuantidadeDezenasSorteadasEmConcurso = 6;
            QuantidadeDezenasRepetidasSemPremio = 3;
            DezenaMaximaPossivel = 60;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 60;
            TotalEmSequenciaMaxima = 1;
            DiferencaMaximaParImpar = 1;
        }
        /*
         09 33 45 55 56 59
        04 07 08 11 28 55
        1,7, 11, 12, 14, 48
         */

    }

}
