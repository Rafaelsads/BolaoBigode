using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public class JogoMegaSena : JogosCaixa, IJogosCaixa
    {
        public JogoMegaSena(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 6;
            QuantidadeDezenasSorteadasEmConcurso = 6;
            QuantidadeDezenasRepetidasSemPremio = 4;
            DezenaMaximaPossivel = 59;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 59;
            TotalEmSequenciaMaxima = 2;
            DiferencaMaximaParImpar = 2;
        }


    }

}
