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
            ConsiderarDe = 1;
            ConsiderarAte = 100;
        }
        public int TotalJogosEnviar { get; set; }

        public int TimeManiaTimeInio { get; set; }

        public List<string> JogosSimilares { get; set; }

        public int IntervaloScriptExecucao { get; set; }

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
        private List<int> _numerosUsarNoJogo { get; set; }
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

        public int ConsiderarDe { get; set; }
        public int ConsiderarAte { get; set; }
        public int QuantidadeDezenasJogoMinimoNumerosEscolher { get; set; }
        public int QuantidadeDezenasRepetidasSemPremio { get; set; }
        public int DezenaMaximaPossivel { get; set; }
        public int RandNumeroAleadorioDe { get; set; }
        public int RandNumeroAleadorioAte { get; set; }
        public List<string> JogosDaSorte { get; set; }

        public string JogosDaSorteStringPipe
        {
            get
            {
                return string.Join("|", JogosDaSorte.Take(TotalJogosEnviar));
            }
        }
    }

}
