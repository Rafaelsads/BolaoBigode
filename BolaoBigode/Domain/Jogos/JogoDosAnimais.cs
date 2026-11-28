namespace BolaoBigode.Domain.Jogos
{
    /// <summary>Jogo dos Animais: milhar de 4 dígitos (0 a 9).</summary>
    public class JogoDosAnimais : JogosCaixa
    {
        public JogoDosAnimais(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 4;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 4;

            QuantidadeDezenasRepetidasSemPremio = 4;
            DezenaMinimaPossivel = 0;
            DezenaMaximaPossivel = 9;
            RandNumeroAleatorioDe = 0;
            RandNumeroAleatorioAte = 9;
            QuantidadeDezenasSorteadasEmConcurso = 4;
        }
    }
}
