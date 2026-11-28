namespace BolaoBigode.Domain.Jogos
{
    public class JogoTimeMania : JogosCaixa
    {
        public JogoTimeMania(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 10;
            QuantidadeDezenasSorteadasEmConcurso = 7;
            QuantidadeDezenasRepetidasSemPremio = 5;
            DezenaMaximaPossivel = 80;
            RandNumeroAleatorioDe = 1;
            RandNumeroAleatorioAte = 80;
            TotalEmSequenciaMaxima = 4;
            DezenaMinimaPossivel = 1;
        }
    }
}
