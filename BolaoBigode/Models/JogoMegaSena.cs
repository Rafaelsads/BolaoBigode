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
            DezenaMaximaPossivel = 60;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 60;
            TotalEmSequenciaMaxima = 2;
            DiferencaMaximaParImpar = 1;
        }


    }

}
