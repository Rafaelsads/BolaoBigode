using BolaoVille.Domain.Loterias;

namespace BolaoVille.Domain.Jogos
{
    /// <summary>Jogo dos Animais: milhar de 4 dígitos (0 a 9).</summary>
    public class JogoDosAnimais : JogosCaixa
    {
        public JogoDosAnimais(IJogosCaixa jogo) : base(jogo, TipoConcurso.JogoDosAnimais)
        {
            QuantidadeDezenasJogoMaximoNumerosEscolher = 4;
            QuantidadeDezenasRepetidasSemPremio = 4;
        }
    }
}
