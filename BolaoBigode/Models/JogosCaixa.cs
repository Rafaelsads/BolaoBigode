using BolaoBigode.Models.Enuns;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Models
{
    public class JogosCaixa : IJogosCaixa
    {
        public JogosCaixa()
        {
            JogosDaSorte = new List<string>();
            JogosSimilares = new List<string>();
            NumerosUsarNoJogo = new List<int>();
            IntervaloScriptExecucao = 5000;
            ConsiderarDe = 0;
            ConsiderarAte = 100;
            TotalJogosEnviar = 100;
            DiferencaMaximaParImpar = 2;
            DezenaMinimaPossivel = 1;
        }
        public JogosCaixa(IJogosCaixa jogo)
        {
            QuantidadeDezenasJogoMinimoNumerosEscolher = jogo.QuantidadeDezenasJogoMinimoNumerosEscolher;
            QuantidadeDezenasRepetidasSemPremio = jogo.QuantidadeDezenasRepetidasSemPremio;
            DezenaMaximaPossivel = jogo.DezenaMaximaPossivel;
            DezenaMinimaPossivel = jogo.DezenaMinimaPossivel;
            RandNumeroAleadorioDe = jogo.RandNumeroAleadorioDe;
            RandNumeroAleadorioAte = jogo.RandNumeroAleadorioAte;
            NumerosIgnorarJogo = jogo.NumerosIgnorarJogo;
            NumerosIgnorarJogoView = jogo.NumerosIgnorarJogoView;
            NumerosUsarNoJogo = jogo.NumerosUsarNoJogo;
            NumerosUsarNoJogoView = jogo.NumerosUsarNoJogoView;
            ConsiderarDe = jogo.ConsiderarDe;
            ConsiderarAte = jogo.ConsiderarAte;
            TipoConcurso = jogo.TipoConcurso;
            QuantidadeDezenasSorteadasEmConcurso = jogo.QuantidadeDezenasSorteadasEmConcurso;
        }

        public int? TotalJogosEnviar { get; set; }
        public int TotalEmSequenciaMaxima { get; set; }

        public int TotalEmSequenciaMinima { get; set; }

        // A maioria dos sorteios tem relacao equilibrada entre números impares e pares.
        public int DiferencaMaximaParImpar { get; set; }

        public TipoConcurso TipoConcurso { get; set; }

        public int TimeManiaTimeInio { get; set; }
        public int DiaDeSorteInio { get; set; }
        public int? ConsiderarDe { get; set; }
        public int? ConsiderarAte { get; set; }
        public int QuantidadeDezenasJogoMinimoNumerosEscolher { get; set; }

        private int _quantidadeDezenasJogoMaximoNumerosEscolher { get; set; }
        public int QuantidadeDezenasJogoMaximoNumerosEscolher
        {
            get
            {
                if (_quantidadeDezenasJogoMaximoNumerosEscolher == 0)
                    return QuantidadeDezenasJogoMinimoNumerosEscolher;
                return _quantidadeDezenasJogoMaximoNumerosEscolher;
            }

            set
            {
                _quantidadeDezenasJogoMaximoNumerosEscolher = value;
            }
        }

        public int AumentarNumeroDeDezenasEscolher
        {
            get
            {

                return QuantidadeDezenasJogoMaximoNumerosEscolher - QuantidadeDezenasJogoMinimoNumerosEscolher;
            }
        }

        public int QuantidadeDezenasSorteadasEmConcurso { get; set; }
        public int QuantidadeDezenasRepetidasSemPremio { get; set; }
        public int DezenaMaximaPossivel { get; set; }
        public int DezenaMinimaPossivel { get; set; }
        public int RandNumeroAleadorioDe { get; set; }
        public int RandNumeroAleadorioAte { get; set; }

        public List<string> JogosSimilares { get; set; }

        public int IntervaloScriptExecucao { get; set; }
        public Dictionary<int, int> HistoricoSequenciaJogo { get; set; }
        private List<int> _numerosIgnorarJogo { get; set; }
        public List<int> NumerosIgnorarJogo
        {
            get { return _numerosIgnorarJogo; }
            set
            {
                if (value == null)
                    _numerosIgnorarJogo = new List<int>();
                else
                    _numerosIgnorarJogo = value;
            }
        }
        public string NumerosIgnorarJogoView { get; set; }
        private List<int> _numerosUsarNoJogo { get; set; }

        public string NumerosUsarNoJogoView { get; set; }
        public List<decimal> PercentuaisParHistorico { get; set; }
        public List<int> NumerosUsarNoJogo
        {
            get { return _numerosUsarNoJogo; }
            set
            {
                if (value == null)
                    _numerosUsarNoJogo = new List<int>();
                else
                    _numerosUsarNoJogo = value;
            }
        }

        public List<string> MensagensTeste { get; set; }

        public List<string> JogosDaSorte { get; set; }

        public List<string> JogosDaSorteExibir
        {
            get
            {
                var t = TotalJogosEnviar;
                if (t == null || t == 0)
                {
                    return new List<string>();
                }
                return JogosDaSorte.Take((int)t).ToList();
            }
        }

        public string JogosDaSorteStringPipe
        {
            get
            {
                var t = TotalJogosEnviar;
                if (t == null || t == 0)
                {
                    return string.Join("|", JogosDaSorte);
                }

                return string.Join("|", JogosDaSorte.Take((int)t));
            }
        }

        public Dictionary<int, int> RepeticoesColunaDezena { get; set; }
        public Dictionary<int, int> MinimoDezenasPorColuna { get; set; }
        public Dictionary<int, int> MaximoDezenasPorColuna { get; set; }
    }

}
