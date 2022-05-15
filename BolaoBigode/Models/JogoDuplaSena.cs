using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public class JogoDuplaSena : JogosCaixa, IJogosCaixa
    {
        public JogoDuplaSena(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 6;
            QuantidadeDezenasRepetidasSemPremio = 3;
            IntervaloScriptExecucao = 300;
            DezenaMaximaPossivel = 50;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 50;
            TotalEmSequenciaMaxima = 2;
            DiferencaMaximaParImpar = 2;
            QuantidadeDezenasSorteadasEmConcurso = 6;
        }
    }

}
