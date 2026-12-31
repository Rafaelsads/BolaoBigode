using BolaoVille.Domain.Loterias;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Domain.Jogos
{
    /// <summary>
    /// Implementação base de <see cref="IJogosCaixa"/>. As subclasses
    /// (<see cref="JogoMegaSena"/>, <see cref="JogoQuina"/>...) aplicam as
    /// regras de cada modalidade.
    /// </summary>
    public class JogosCaixa : IJogosCaixa
    {
        private int _quantidadeDezenasJogoMaximo;
        private List<int> _numerosIgnorarJogo = new List<int>();
        private List<int> _numerosUsarNoJogo = new List<int>();
        private List<string> _jogosFavoritos = new List<string>();

        public JogosCaixa()
        {
            IntervaloScriptExecucao = 5000;
            ConsiderarDe = 0;
            ConsiderarAte = 100;
            TotalJogosEnviar = 100;
            DezenaMinimaPossivel = 1;
        }

        /// <summary>Copia os parâmetros informados pelo usuário.</summary>
        public JogosCaixa(IJogosCaixa jogo) : this()
        {
            TipoConcurso = jogo.TipoConcurso;
            TotalJogosEnviar = jogo.TotalJogosEnviar;
            TimeManiaTimeInicio = jogo.TimeManiaTimeInicio;
            DiaDeSorteInicio = jogo.DiaDeSorteInicio;
            QuantidadeDezenasJogoMinimoNumerosEscolher = jogo.QuantidadeDezenasJogoMinimoNumerosEscolher;
            QuantidadeDezenasRepetidasSemPremio = jogo.QuantidadeDezenasRepetidasSemPremio;
            QuantidadeDezenasSorteadasEmConcurso = jogo.QuantidadeDezenasSorteadasEmConcurso;
            DezenaMaximaPossivel = jogo.DezenaMaximaPossivel;
            DezenaMinimaPossivel = jogo.DezenaMinimaPossivel;
            RandNumeroAleatorioDe = jogo.RandNumeroAleatorioDe;
            RandNumeroAleatorioAte = jogo.RandNumeroAleatorioAte;
            NumerosIgnorarJogo = jogo.NumerosIgnorarJogo;
            NumerosIgnorarJogoView = jogo.NumerosIgnorarJogoView;
            NumerosUsarNoJogo = jogo.NumerosUsarNoJogo;
            NumerosUsarNoJogoView = jogo.NumerosUsarNoJogoView;
            ConsiderarDe = jogo.ConsiderarDe;
            ConsiderarAte = jogo.ConsiderarAte;
            JogosFavoritos = jogo.JogosFavoritos;
        }

        /// <summary>
        /// Copia os parâmetros informados pelo usuário e aplica as regras da
        /// <paramref name="modalidade"/> que vêm do <see cref="CatalogoLoterias"/>:
        /// dezenas por aposta, dezenas sorteadas e a faixa das dezenas.
        /// </summary>
        protected JogosCaixa(IJogosCaixa jogo, TipoConcurso modalidade) : this(jogo)
        {
            var loteria = CatalogoLoterias.Obter(modalidade);
            QuantidadeDezenasJogoMinimoNumerosEscolher = loteria.DezenasPorAposta;
            QuantidadeDezenasSorteadasEmConcurso = loteria.DezenasSorteadas;
            DezenaMinimaPossivel = loteria.DezenaMinima;
            DezenaMaximaPossivel = loteria.DezenaMaxima;
            RandNumeroAleatorioDe = loteria.DezenaMinima;
            RandNumeroAleatorioAte = loteria.DezenaMaxima;
        }

        public TipoConcurso TipoConcurso { get; set; }
        public int? TotalJogosEnviar { get; set; }
        public int TimeManiaTimeInicio { get; set; }
        public int DiaDeSorteInicio { get; set; }
        public int IntervaloScriptExecucao { get; set; }
        public int? ConsiderarDe { get; set; }
        public int? ConsiderarAte { get; set; }

        public int TotalEmSequenciaMaxima { get; set; }
        public int TotalEmSequenciaMinima { get; set; }

        public int QuantidadeDezenasJogoMinimoNumerosEscolher { get; set; }

        /// <summary>Quando não informado, é igual ao mínimo.</summary>
        public int QuantidadeDezenasJogoMaximoNumerosEscolher
        {
            get => _quantidadeDezenasJogoMaximo == 0 ? QuantidadeDezenasJogoMinimoNumerosEscolher : _quantidadeDezenasJogoMaximo;
            set => _quantidadeDezenasJogoMaximo = value;
        }

        public int AumentarNumeroDeDezenasEscolher =>
            QuantidadeDezenasJogoMaximoNumerosEscolher - QuantidadeDezenasJogoMinimoNumerosEscolher;

        public int QuantidadeDezenasSorteadasEmConcurso { get; set; }
        public int QuantidadeDezenasRepetidasSemPremio { get; set; }
        public int DezenaMaximaPossivel { get; set; }
        public int DezenaMinimaPossivel { get; set; }
        public int RandNumeroAleatorioDe { get; set; }
        public int RandNumeroAleatorioAte { get; set; }

        public List<int> NumerosIgnorarJogo
        {
            get => _numerosIgnorarJogo;
            set => _numerosIgnorarJogo = value ?? new List<int>();
        }

        public string NumerosIgnorarJogoView { get; set; }

        public List<int> NumerosUsarNoJogo
        {
            get => _numerosUsarNoJogo;
            set => _numerosUsarNoJogo = value ?? new List<int>();
        }

        public string NumerosUsarNoJogoView { get; set; }

        public List<string> JogosFavoritos
        {
            get => _jogosFavoritos;
            set => _jogosFavoritos = value ?? new List<string>();
        }

        public List<string> JogosDaSorte { get; set; } = new List<string>();
        public List<string> JogosSimilares { get; set; } = new List<string>();

        public Dictionary<int, int> HistoricoSequenciaJogo { get; set; }
        public List<decimal> PercentuaisParHistorico { get; set; }
        public Dictionary<int, int> RepeticoesColunaDezena { get; set; }
        public Dictionary<int, int> MinimoDezenasPorColuna { get; set; }
        public Dictionary<int, int> MaximoDezenasPorColuna { get; set; }

        /// <summary>Jogos que entram no script (limitados a <see cref="TotalJogosEnviar"/>).</summary>
        public List<string> JogosDaSorteExibir =>
            TotalJogosEnviar.GetValueOrDefault() <= 0
                ? new List<string>()
                : JogosDaSorte.Take(TotalJogosEnviar.Value).ToList();

        public string JogosDaSorteStringPipe =>
            TotalJogosEnviar.GetValueOrDefault() <= 0
                ? string.Join("|", JogosDaSorte)
                : string.Join("|", JogosDaSorte.Take(TotalJogosEnviar.Value));
    }
}
