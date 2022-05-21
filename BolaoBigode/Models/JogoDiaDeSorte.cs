namespace BolaoBigode.Models
{
    public class JogoDiaDeSorte : JogosCaixa, IJogosCaixa
    {
        public JogoDiaDeSorte(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 7;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 7;
            QuantidadeDezenasRepetidasSemPremio = 4;
            QuantidadeDezenasSorteadasEmConcurso = 7;
            DezenaMaximaPossivel = 31;
            RandNumeroAleadorioDe = 1;
            RandNumeroAleadorioAte = 31;
            TotalEmSequenciaMaxima = 3;
            DiferencaMaximaParImpar = 2;
        }
    }
}
