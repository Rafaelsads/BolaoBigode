using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public class JogoQuina : JogosCaixa, IJogosCaixa
    {
        public JogoQuina(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 10;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 15;
            QuantidadeDezenasRepetidasSemPremio = 2;
            DezenaMaximaPossivel = 80;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 80;
            TotalEmSequenciaMaxima = 1;
            DiferencaMaximaParImpar = 4;
            QuantidadeDezenasSorteadasEmConcurso = 5;
        }


    }

}
