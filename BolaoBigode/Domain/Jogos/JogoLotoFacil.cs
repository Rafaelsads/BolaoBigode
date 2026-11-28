namespace BolaoBigode.Domain.Jogos
{
    public class JogoLotoFacil : JogosCaixa
    {
        public JogoLotoFacil(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 15;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 16;

            // COMO 14 é o prêmio relevante para não existir jogos repetidos, então excluí só os de 14 repetidos.
            QuantidadeDezenasRepetidasSemPremio = 12;
            DezenaMaximaPossivel = 25;
            RandNumeroAleatorioDe = 1;
            RandNumeroAleatorioAte = 25;
            //TotalEmSequenciaMaxima = 7;
            QuantidadeDezenasSorteadasEmConcurso = 15;
        }
    }
}
