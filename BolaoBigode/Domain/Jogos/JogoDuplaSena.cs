
namespace BolaoBigode.Domain.Jogos
{
    public class JogoDuplaSena : JogosCaixa
    {
        public JogoDuplaSena(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 6;
            QuantidadeDezenasRepetidasSemPremio = 3;
            IntervaloScriptExecucao = 300;
            DezenaMaximaPossivel = 50;
            RandNumeroAleatorioDe = 1;
            RandNumeroAleatorioAte = 50;
            TotalEmSequenciaMaxima = 2;
            QuantidadeDezenasSorteadasEmConcurso = 6;
        }
    }
}
