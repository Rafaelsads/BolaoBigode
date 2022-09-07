using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BolaoBigode.Models
{
    public class ConfResultado
    {
        public ConfResultado()
        {
            ResultadoSorteio = string.Empty;
            JogosRealizados = new List<string>();
            NumerosJogoVerificar = new List<int>();
            Resultado = new List<JogoPremiado>();
            FrequenciaNumerosJogados = new Dictionary<int, int>();
        }

        public ConfResultado(string resultado, string jogos, decimal premio)
        {
            FrequenciaNumerosJogados = new Dictionary<int, int>();
            // Zero é o prêmio máximo
            PremiadoComAteXNumerosSemAcerto = 4;
            Premio = premio;
            Resultado = new List<JogoPremiado>();
            JogosRealizados = jogos.Trim().Split('|').ToList();

            if (resultado != null)
            {
                ResultadoSorteio = resultado.Trim();
                NumerosJogoVerificar = ResultadoSorteio.Split(',').Select(Int32.Parse).OrderBy(o => o).ToList();


                foreach (var jogoCheck in JogosRealizados)
                {
                    var numerosJogados = jogoCheck.Split(',').Select(Int32.Parse).OrderBy(o => o).ToList();
                    var naoLocalizados = numerosJogados.Except(NumerosJogoVerificar);
                    var faltouXNumerosParaGanhar = naoLocalizados.Count();
                    if (faltouXNumerosParaGanhar <= PremiadoComAteXNumerosSemAcerto)
                    {
                        Resultado.Add(new JogoPremiado(numerosJogados, naoLocalizados, Premio));
                    }
                }
            }
            NumerosJogadosTotais();
        }

        public decimal Premio { get; set; }

        public string ResultadoSorteio { get; set; }
        public List<JogoPremiado> Resultado { get; set; }
        public int PremiadoComAteXNumerosSemAcerto { get; set; }
        public int DezenasMinimasJogo { get; set; } = 15;
        public List<string> JogosRealizados { get; set; }
        public List<int> NumerosJogoVerificar { get; set; }

        public Dictionary<int, int> FrequenciaNumerosJogados { get; set; }

        private void NumerosJogadosTotais()
        {
            foreach(var jogo in JogosRealizados)
            {
                var numerosJogados = jogo.Split(',').Select(Int32.Parse).OrderBy(o => o).ToList();

                var diff = numerosJogados.Count() - DezenasMinimasJogo;
                var repeticoes = 1;

                // TODO: TEM QUE APLICAR O CALCULO FATORIAL.
                if (diff > 0)
                {
                    while (diff > 0)
                    {
                        diff--;
                        // um jogo de 16 número onde o minimo é 15, o mesmo número se repete 15 vezes
                        repeticoes = repeticoes * DezenasMinimasJogo;
                    }
                }

                foreach (var n in numerosJogados)
                {
                    var v = 0;
                    if(FrequenciaNumerosJogados.TryGetValue(n, out v))
                    {
                        FrequenciaNumerosJogados[n] = FrequenciaNumerosJogados[n] + repeticoes;
                    }
                    else
                    {
                        FrequenciaNumerosJogados.Add(n, repeticoes);
                    }
                }
            }
        }
        public Decimal TotalPremio
        {
            get
            {
                return Resultado.Select(s => s.ValorPremio).Sum();
            }
        }
    }

    public class JogoPremiado
    {
        public JogoPremiado(List<int> jogoR, IEnumerable<int> naoAcertos, Decimal premio)
        {
            NaoAcertos = naoAcertos.ToList();
            JogoRealizado = jogoR;
            Acertos = JogoRealizado.Where(w => !NaoAcertos.Contains(w)).ToList();
            Premio = premio;
        }

        public List<int> JogoRealizado { get; set; }
        public List<int> Acertos { get; set; }
        public List<int> NaoAcertos { get; set; }
        public Decimal Premio { get; set; }

        public Decimal ValorPremio
        {
            get
            {
                var nAcerto = Acertos.Count();
          
                if (nAcerto == 11)
                    return 5;
                if (nAcerto == 12)
                    return 10;
                if (nAcerto == 13)
                    return 25;
                if (nAcerto == 14)
                    return 3000;
                if (nAcerto == 15)
                    return Premio;
                return 0;
            }
        }

        public override string ToString()
        {
            var nAcerto = Acertos.Count();
            var sb = new StringBuilder();
            foreach (var n in JogoRealizado)
                sb.Append(string.Format("<span style='color: {0}'>{1}</span>-", NaoAcertos.Contains(n) ? "red" : "blue", n));
            sb.Append("Acertos : ").Append(nAcerto).Append("");

            sb.Append("-Prêmio : R$ ").Append(ValorPremio).Append(",00");

            return sb.ToString();
        }
    }
}
