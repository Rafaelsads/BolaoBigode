using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public class JogoQuina : JogosCaixa, IJogosCaixa
    {
        public JogoQuina(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 5;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 5;
            QuantidadeDezenasRepetidasSemPremio = 2;
            DezenaMaximaPossivel = 80;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 80;
            //TotalEmSequenciaMaxima = 7;
            DiferencaMaximaParImpar = 2;
            QuantidadeDezenasSorteadasEmConcurso = 5;
        }


    }

}
