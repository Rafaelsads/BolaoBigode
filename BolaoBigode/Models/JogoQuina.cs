using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public class JogoQuina : JogosCaixa, IJogosCaixa
    {
        public JogoQuina(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 10;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 15;

            // Os jogos tem 15 dezenas, então a interseção média entre dois jogos é ~2,8 (15 * 15 / 80).
            // Mantendo a mesma proporção usada nos jogos de 6 dezenas (3/6), o limite fica em 7 repetidas.
            QuantidadeDezenasRepetidasSemPremio = 7;
            DezenaMaximaPossivel = 80;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 80;
            TotalEmSequenciaMaxima = 1;
            DiferencaMaximaParImpar = 4;
            QuantidadeDezenasSorteadasEmConcurso = 5;
        }


    }

}
