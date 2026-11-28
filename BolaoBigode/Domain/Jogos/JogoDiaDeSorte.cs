namespace BolaoBigode.Domain.Jogos
{
    public class JogoDiaDeSorte : JogosCaixa
    {
        public JogoDiaDeSorte(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 7;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 7;
            QuantidadeDezenasRepetidasSemPremio = 4;
            QuantidadeDezenasSorteadasEmConcurso = 7;
            DezenaMaximaPossivel = 31;
            RandNumeroAleatorioDe = 1;
            RandNumeroAleatorioAte = 31;
            TotalEmSequenciaMaxima = 3;
        }
    }
}
