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
    }

}
