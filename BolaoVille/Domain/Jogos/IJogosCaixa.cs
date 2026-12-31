using BolaoVille.Domain.Loterias;
using System.Collections.Generic;

namespace BolaoVille.Domain.Jogos
{
    /// <summary>
    /// Parâmetros e resultado de uma geração de jogos para uma modalidade.
    /// </summary>
    public interface IJogosCaixa
    {
        TipoConcurso TipoConcurso { get; set; }

        /// <summary>Quantidade de jogos solicitada.</summary>
        int? TotalJogosEnviar { get; set; }

        /// <summary>Posição do time do coração na lista da Caixa (Timemania).</summary>
        int TimeManiaTimeInicio { get; set; }

        /// <summary>Posição do mês da sorte (Dia de Sorte).</summary>
        int DiaDeSorteInicio { get; set; }

        int IntervaloScriptExecucao { get; set; }

        List<int> NumerosIgnorarJogo { get; set; }
        string NumerosIgnorarJogoView { get; set; }
        List<int> NumerosUsarNoJogo { get; set; }
        string NumerosUsarNoJogoView { get; set; }

        /// <summary>Janela do histórico (posições, mais recente = 0) usada nas estatísticas.</summary>
        int? ConsiderarDe { get; set; }
        int? ConsiderarAte { get; set; }

        /// <summary>Quantidade mínima de dezenas marcadas em cada jogo.</summary>
        int QuantidadeDezenasJogoMinimoNumerosEscolher { get; set; }
        int QuantidadeDezenasJogoMaximoNumerosEscolher { get; set; }
        int QuantidadeDezenasSorteadasEmConcurso { get; set; }
        int QuantidadeDezenasRepetidasSemPremio { get; set; }
        int DezenaMaximaPossivel { get; set; }
        int DezenaMinimaPossivel { get; set; }
        int RandNumeroAleatorioDe { get; set; }
        int RandNumeroAleatorioAte { get; set; }

        /// <summary>
        /// Jogos favoritos enviados junto ("1,5,12,..."): entram primeiro em
        /// <see cref="JogosDaSorte"/> e contam em <see cref="TotalJogosEnviar"/>.
        /// </summary>
        List<string> JogosFavoritos { get; set; }

        List<string> JogosDaSorte { get; set; }
        List<string> JogosSimilares { get; set; }
        string JogosDaSorteStringPipe { get; }

        int TotalEmSequenciaMaxima { get; set; }
        int TotalEmSequenciaMinima { get; set; }

        /// <summary>Quantidade de sorteios do histórico por tamanho da maior sequência.</summary>
        Dictionary<int, int> HistoricoSequenciaJogo { get; set; }

        List<decimal> PercentuaisParHistorico { get; set; }
        Dictionary<int, int> RepeticoesColunaDezena { get; set; }

        /// <summary>Menor quantidade de dezenas por coluna (1-9, 10-19, ...) aceita nos jogos.</summary>
        Dictionary<int, int> MinimoDezenasPorColuna { get; set; }

        /// <summary>Maior quantidade de dezenas por coluna (1-9, 10-19, ...) aceita nos jogos.</summary>
        Dictionary<int, int> MaximoDezenasPorColuna { get; set; }

        int AumentarNumeroDeDezenasEscolher { get; }
    }
}
