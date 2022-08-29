namespace BolaoBigode.Models
{
    public class JogoLotoFacil : JogosCaixa, IJogosCaixa
    {
        public JogoLotoFacil(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 15;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 15;

            // COMO 14 é o prêmio relevante para não existir jogos repetidos, então excluí só os de 14 repetidos.
            QuantidadeDezenasRepetidasSemPremio = 12;
            DezenaMaximaPossivel = 25;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 25;
            //TotalEmSequenciaMaxima = 7;
            DiferencaMaximaParImpar = 3;
            QuantidadeDezenasSorteadasEmConcurso = 15;
        }
    }

}
