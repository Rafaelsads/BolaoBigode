using BolaoBigode.Models.Enuns;
using System;
using System.Collections.Generic;

namespace BolaoBigode.Models
{
    public interface IJogosCaixa
    {
        int? TotalJogosEnviar { get; set; }

        int TimeManiaTimeInio { get; set; }
        int DiaDeSorteInio { get; set; }

        List<string> JogosSimilares { get; set; }

        TipoConcurso TipoConcurso { get; set; }

        int IntervaloScriptExecucao { get; set; }

        List<int> NumerosIgnorarJogo { get; set; }
        string NumerosIgnorarJogoView { get; set; }
        List<int> NumerosUsarNoJogo { get; set; }
        string NumerosUsarNoJogoView { get; set; }

        List<string> MensagensTeste { get; set; }

        int? ConsiderarDe { get; set; }
        int? ConsiderarAte { get; set; }

        /// <summary>
        /// Quantidade minima de dezenas que devem ser marcadas em cada jogo
        /// </summary>
        int QuantidadeDezenasJogoMinimoNumerosEscolher { get; set; }
        int QuantidadeDezenasJogoMaximoNumerosEscolher { get; set; }
        int QuantidadeDezenasSorteadasEmConcurso { get; set; }

        [Obsolete("Não é mais utilizado")]
        int DiferencaMaximaParImpar { get; set; }
        int QuantidadeDezenasRepetidasSemPremio { get; set; }
        int DezenaMaximaPossivel { get; set; }
        int DezenaMinimaPossivel { get; set; }
        int RandNumeroAleadorioDe { get; set; }
        int RandNumeroAleadorioAte { get; set; }
        List<string> JogosDaSorte { get; set; }

        string JogosDaSorteStringPipe { get; }
        int TotalEmSequenciaMaxima { get; set; }
        int TotalEmSequenciaMinima { get; set; }

        /// <summary>
        /// Fornece o histório de sorteio com sequencias
        /// </summary>
        Dictionary<int, int> HistoricoSequenciaJogo { get; set; }

        List<decimal> PercentuaisParHistorico { get; set; }
        Dictionary<int, int> RepeticoesColunaDezena { get; set; }

        /// <summary>
        /// Menor quantidade de dezenas que apareceu em cada coluna de dezena (1-9, 10-19, ...)
        /// nos sorteios do histórico considerado.
        /// </summary>
        Dictionary<int, int> MinimoDezenasPorColuna { get; set; }

        /// <summary>
        /// Maior quantidade de dezenas que apareceu em cada coluna de dezena (1-9, 10-19, ...)
        /// nos sorteios do histórico considerado.
        /// </summary>
        Dictionary<int, int> MaximoDezenasPorColuna { get; set; }

        public int AumentarNumeroDeDezenasEscolher { get;}
    }
}