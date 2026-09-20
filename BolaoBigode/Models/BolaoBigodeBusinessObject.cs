using BolaoBigode.Models.Repository;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Models
{
    public class BolaoBigodeBusinessObject
    {
        private readonly JogosRepository _jogosRepository;
        private static readonly Random _random = new Random();

        /// <summary>
        /// Quantidade máxima de tentativas consecutivas sem gerar um jogo novo.
        /// Evita loop infinito quando o espaço de combinações possíveis se esgota.
        /// </summary>
        private const int MaxTentativasSemNovoJogo = 1000;

        public IJogosCaixa JogosCaixa { get; set; }

        public string TituloPagina => GetTituloPagina();

        public BolaoBigodeBusinessObject(IJogosCaixa jogoCaixa)
        {
            _jogosRepository = new JogosRepository();
            CarregarJogo(jogoCaixa);
        }

        public void CarregarJogo(IJogosCaixa jogoCaixa)
        {
            JogosCaixa = GetNew(jogoCaixa);

            JogosCaixa.NumerosIgnorarJogo = ParseNumeros(jogoCaixa.NumerosIgnorarJogoView);
            JogosCaixa.NumerosUsarNoJogo = ParseNumeros(jogoCaixa.NumerosUsarNoJogoView);
            JogosCaixa.TotalJogosEnviar = jogoCaixa.TotalJogosEnviar ?? 0;
            JogosCaixa.ConsiderarDe = jogoCaixa.ConsiderarDe;
            JogosCaixa.ConsiderarAte = jogoCaixa.ConsiderarAte;

            ValidarPossibilidadeJogos();
            Start();
        }

        private void ValidarPossibilidadeJogos()
        {
            var diff = JogosCaixa.DezenaMaximaPossivel - JogosCaixa.NumerosIgnorarJogo.Count;
            if (diff == 0 || diff < JogosCaixa.QuantidadeDezenasSorteadasEmConcurso)
                throw new InvalidOperationException("Números excluídos torna impossível a montagem de 1 jogo.");
        }

        private static List<int> ParseNumeros(string numeros)
        {
            return string.IsNullOrEmpty(numeros)
                ? new List<int>()
                : numeros.Split(',').Select(int.Parse).Distinct().ToList();
        }

        private IJogosCaixa GetNew(IJogosCaixa jogoCaixa)
        {
            return jogoCaixa.TipoConcurso switch
            {
                Enuns.TipoConcurso.TimeMania => new JogoTimeMania(jogoCaixa),
                Enuns.TipoConcurso.MegaSena => new JogoMegaSena(jogoCaixa),
                Enuns.TipoConcurso.DuplaSena => new JogoDuplaSena(jogoCaixa),
                Enuns.TipoConcurso.LotoFacil => new JogoLotoFacil(jogoCaixa),
                Enuns.TipoConcurso.DiaDeSorte => new JogoDiaDeSorte(jogoCaixa),
                Enuns.TipoConcurso.Quina => new JogoQuina(jogoCaixa),
                Enuns.TipoConcurso.JogoDosAnimais => new JogoDosAnimais(jogoCaixa),
                _ => jogoCaixa
            };
        }

        private string GetTituloPagina()
        {
            return JogosCaixa.TipoConcurso switch
            {
                Enuns.TipoConcurso.TimeMania => "Time Mania",
                Enuns.TipoConcurso.MegaSena => "Mega Sena",
                Enuns.TipoConcurso.DuplaSena => "Dupla Sena",
                Enuns.TipoConcurso.LotoFacil => "Loto Fácil",
                Enuns.TipoConcurso.DiaDeSorte => "Dia de Sorte",
                Enuns.TipoConcurso.Quina => "Quina",
                Enuns.TipoConcurso.JogoDosAnimais => "Dos Animais",
                _ => "Não definido"
            };
        }

        private void Start()
        {
            CarregarHistoricoSequenciaMaximaMinima();
            CarregarSequenciaMaximaEMinima();
            CarregarHistoricoPercentualParImpar();
            CarregarIncidenciaRepeticaoColunaDezena();
            NumerosBolaoGenerico2();
            RetiraJogosComBaixaProbabilidadePorSemelhanca();
        }

        public void NumerosBolaoGenerico2()
        {
            JogosCaixa.JogosDaSorte = new List<string>();
            var historicoSorteios = ObterHistoricoSorteios();

            if (!historicoSorteios.Any()) return;

            ValidarGeracaoPossivel(historicoSorteios);

            var totalLinhas = historicoSorteios.Count;
            var tentativasSemNovoJogo = 0;

            while (JogosCaixa.JogosDaSorte.Count < JogosCaixa.TotalJogosEnviar &&
                   tentativasSemNovoJogo < MaxTentativasSemNovoJogo)
            {
                var numerosJogo = GerarJogoAleatorio(historicoSorteios, totalLinhas);
                var jogoString = string.Join(",", numerosJogo);

                if (JogosCaixa.JogosDaSorte.Contains(jogoString))
                {
                    tentativasSemNovoJogo++;
                    continue;
                }

                JogosCaixa.JogosDaSorte.Add(jogoString);
                tentativasSemNovoJogo = 0;
            }
        }

        private void ValidarGeracaoPossivel(List<List<int>> historico)
        {
            var maxDezenas = JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher;
            var fixos = JogosCaixa.NumerosUsarNoJogo.Distinct().ToList();

            if (fixos.Count > maxDezenas)
                throw new InvalidOperationException("A quantidade de números fixados em 'Utilizar números' é maior que a quantidade de dezenas do jogo.");

            var disponiveis = historico.SelectMany(h => h)
                                       .Distinct()
                                       .Count(n => !JogosCaixa.NumerosIgnorarJogo.Contains(n) && !fixos.Contains(n));

            if (disponiveis < maxDezenas - fixos.Count)
                throw new InvalidOperationException("Não há dezenas suficientes no histórico considerado para montar os jogos solicitados.");
        }

        private List<List<int>> ObterHistoricoSorteios()
        {
            var historicoSorteios = _jogosRepository.GetListaItensPorArquivo((JogosCaixa)JogosCaixa);
            var resultado = new List<List<int>>();

            for (int j = (int)JogosCaixa.ConsiderarDe; j <= JogosCaixa.ConsiderarAte; j++)
            {
                try
                {
                    var numeros = historicoSorteios[j].Split(',').Select(int.Parse).OrderBy(o => o).ToList();
                    resultado.Add(numeros);
                }
                catch { }
            }

            return resultado;
        }

        private List<int> GerarJogoAleatorio(List<List<int>> historico, int totalLinhas)
        {
            var numerosJogo = new List<int>(JogosCaixa.NumerosUsarNoJogo);

            while (numerosJogo.Count < JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher)
            {
                var linha = _random.Next(0, totalLinhas);
                var dezenasSorteadas = historico[linha];
                var coluna = _random.Next(0, dezenasSorteadas.Count);
                var numSelecionado = dezenasSorteadas[coluna];

                if (!JogosCaixa.NumerosIgnorarJogo.Contains(numSelecionado) &&
                    !numerosJogo.Contains(numSelecionado))
                {
                    numerosJogo.Add(numSelecionado);
                }
            }

            return numerosJogo.OrderBy(o => o).ToList();
        }

        private void RetiraJogosComBaixaProbabilidadePorSemelhanca()
        {
            var jogos = JogosCaixa.JogosDaSorte;
            var jogosInvalidos = new HashSet<string>();

            foreach (var jogo in jogos.Where(j => !string.IsNullOrEmpty(j)))
            {
                var numerosJogo = jogo.Split(',').Select(int.Parse).ToList();

                if (!JogoEstaNaSequenciaMaximaEMinima(numerosJogo) || ParImparInvalido(numerosJogo))
                {
                    jogosInvalidos.Add(jogo);
                    continue;
                }

                foreach (var outroJogo in jogos.Where(j => j != jogo && !jogosInvalidos.Contains(j)))
                {
                    if (PossuiRepeticaoExcessiva(numerosJogo, outroJogo))
                    {
                        jogosInvalidos.Add(jogo);
                        break;
                    }
                }
            }

            JogosCaixa.JogosSimilares = jogosInvalidos.ToList();
            JogosCaixa.JogosDaSorte = jogos.Except(jogosInvalidos).ToList();
        }

        private bool PossuiRepeticaoExcessiva(List<int> numerosJogo, string outroJogo)
        {
            var numerosOutro = outroJogo.Split(',').Select(int.Parse).ToList();
            var totalRepetidos = numerosJogo.Intersect(numerosOutro).Count();
            return totalRepetidos > JogosCaixa.QuantidadeDezenasRepetidasSemPremio;
        }

        private bool JogoEstaNaSequenciaMaximaEMinima(List<int> numeros)
        {
            var maiorSequencia = CalcularMaiorSequencia(numeros);
            return maiorSequencia >= JogosCaixa.TotalEmSequenciaMinima &&
                   maiorSequencia <= JogosCaixa.TotalEmSequenciaMaxima;
        }

        private bool ParImparInvalido(List<int> numeros)
        {
            var pares = numeros.Count(n => n % 2 == 0);
            var total = numeros.Count;
            var percentualPar = pares * 100 / total;

            return percentualPar <= 30 || percentualPar >= 70;
        }

        public void CarregarHistoricoSequenciaMaximaMinima()
        {
            var sequencias = Enumerable.Range(1, JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher - 1)
                                       .ToDictionary(i => i, i => 0);

            var historico = ObterHistoricoSorteios();

            foreach (var jogo in historico)
            {
                var maiorSequencia = CalcularMaiorSequencia(jogo);
                sequencias[maiorSequencia]++;
            }

            JogosCaixa.HistoricoSequenciaJogo = sequencias;
        }

        private int CalcularMaiorSequencia(List<int> numeros)
        {
            if (!numeros.Any()) return 0;

            var sequenciaAtual = 1;
            var maiorSequencia = 1;
            var anterior = numeros[0];

            for (int i = 1; i < numeros.Count; i++)
            {
                if (numeros[i] == anterior + 1)
                {
                    sequenciaAtual++;
                    maiorSequencia = Math.Max(maiorSequencia, sequenciaAtual);
                }
                else
                {
                    sequenciaAtual = 1;
                }
                anterior = numeros[i];
            }

            return maiorSequencia;
        }

        public void CarregarHistoricoPercentualParImpar()
        {
            var percentuais = new List<decimal>();
            var historico = ObterHistoricoSorteios();

            foreach (var jogo in historico)
            {
                var pares = jogo.Count(n => n % 2 == 0);
                var percentual = (pares * 100m) / JogosCaixa.QuantidadeDezenasSorteadasEmConcurso;
                percentuais.Add(percentual);
            }

            JogosCaixa.PercentuaisParHistorico = percentuais;
        }

        public void CarregarIncidenciaRepeticaoColunaDezena()
        {
            var totais = new Dictionary<int, int>();
            var historico = ObterHistoricoSorteios();

            foreach (var jogo in historico)
            {
                totais = CalcularIncidenciaDezena(jogo, totais);
            }

            JogosCaixa.RepeticoesColunaDezena = totais;
        }

        private Dictionary<int, int> CalcularIncidenciaDezena(List<int> numeros, Dictionary<int, int> totais = null)
        {
            if (totais == null || !totais.Any())
            {
                totais = Enumerable.Range(0, 10).ToDictionary(i => i, i => 0);
            }

            foreach (var numero in numeros)
            {
                var chave = numero <= 9 ? 0 : int.Parse(numero.ToString()[0].ToString());
                totais[chave]++;
            }

            return totais;
        }

        public void CarregarSequenciaMaximaEMinima()
        {
            var totalJogos = JogosCaixa.HistoricoSequenciaJogo.Values.Sum();
            var percentualAlvo = JogosCaixa.TipoConcurso == Enuns.TipoConcurso.DiaDeSorte ? 95 : 85;

            var sequenciasValidas = new List<int>();
            var somaAcumulada = 0;

            foreach (var item in JogosCaixa.HistoricoSequenciaJogo.OrderByDescending(x => x.Value))
            {
                somaAcumulada += item.Value;
                sequenciasValidas.Add(item.Key);

                if (totalJogos > 0 && (somaAcumulada * 100 / totalJogos) > percentualAlvo)
                    break;
            }

            JogosCaixa.TotalEmSequenciaMinima = sequenciasValidas.Min();
            JogosCaixa.TotalEmSequenciaMaxima = sequenciasValidas.Max();
        }
    }
}
