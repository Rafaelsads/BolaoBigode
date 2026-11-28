namespace BolaoBigode.Domain.Jogos
{
    /// <summary>
    /// Quina: jogos simples de 5 dezenas, de 1 a 80. Gerados pelo perfil do
    /// histórico (GeradorPorPerfil), sem repetir combinações já sorteadas.
    /// </summary>
    public class JogoQuina : JogosCaixa
    {
        public JogoQuina(IJogosCaixa jogo) : base(jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = 5;
            QuantidadeDezenasJogoMaximoNumerosEscolher = 5;
            QuantidadeDezenasSorteadasEmConcurso = 5;
            QuantidadeDezenasRepetidasSemPremio = 2;
            DezenaMaximaPossivel = 80;
            RandNumeroAleatorioDe = 1;
            RandNumeroAleatorioAte = 80;
            TotalEmSequenciaMaxima = 1;
        }
    }
}
