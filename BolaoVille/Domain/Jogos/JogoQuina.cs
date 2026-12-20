using BolaoVille.Domain.Loterias;

namespace BolaoVille.Domain.Jogos
{
    /// <summary>
    /// Quina: jogos simples de 5 dezenas, de 1 a 80. Gerados pelo perfil do
    /// histórico (GeradorPorPerfil), sem repetir combinações já sorteadas.
    /// </summary>
    public class JogoQuina : JogosCaixa
    {
        public JogoQuina(IJogosCaixa jogo) : base(jogo, TipoConcurso.Quina)
        {
            QuantidadeDezenasJogoMaximoNumerosEscolher = 5;
            QuantidadeDezenasRepetidasSemPremio = 2;
            TotalEmSequenciaMaxima = 1;
        }
    }
}
