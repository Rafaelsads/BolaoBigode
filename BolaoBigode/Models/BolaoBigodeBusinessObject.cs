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

        /// <summary>
        /// Cobertura mínima do histórico usada para montar as faixas de valores aceitas.
        /// </summary>
        private const int PercentualCoberturaHistorico = 85;

        /// <summary>
        /// Faixa de percentual de dezenas pares encontrada no histórico.
        /// </summary>
        private decimal _percentualParMinimo = 0;
        private decimal _percentualParMaximo = 100;

        /// <summary>
        /// Relação entre a quantidade de dezenas do jogo e a média de dezenas dos sorteios
        /// do histórico. As faixas estatísticas são montadas a partir dos sorteios, então
        /// precisam ser projetadas para o tamanho do jogo que está sendo gerado.
        /// </summary>
        private decimal _fatorTamanhoJogo = 1;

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
            var historicoSorteios = ObterHistoricoSorteios();

            _fatorTamanhoJogo = CalcularFatorTamanhoJogo(historicoSorteios);

            CarregarHistoricoSequenciaMaximaMinima(historicoSorteios);
            CarregarSequenciaMaximaEMinima();
            CarregarHistoricoPercentualParImpar(historicoSorteios);
            CarregarFaixaPercentualParImpar();
            CarregarIncidenciaRepeticaoColunaDezena(historicoSorteios);
            GerarJogos(historicoSorteios);
        }

        /// <summary>
        /// Gera os jogos e valida cada candidato antes de aceitá-lo.
        /// Jogos reprovados não são aproveitados, então a geração continua tentando
        /// até atingir o total de jogos solicitado ou esgotar as tentativas.
        /// </summary>
        private void GerarJogos(List<List<int>> historicoSorteios)
        {
            JogosCaixa.JogosDaSorte = new List<string>();
            JogosCaixa.JogosSimilares = new List<string>();

            if (!historicoSorteios.Any()) return;

            ValidarGeracaoPossivel(historicoSorteios);

            var totalLinhas = historicoSorteios.Count;
            var jogosAceitos = new List<List<int>>();
            var tentativasSemNovoJogo = 0;

            while (JogosCaixa.JogosDaSorte.Count < JogosCaixa.TotalJogosEnviar &&
                   tentativasSemNovoJogo < MaxTentativasSemNovoJogo)
            {
                var numerosJogo = GerarJogoAleatorio(historicoSorteios, totalLinhas);

                if (!JogoValido(numerosJogo))
                {
                    tentativasSemNovoJogo++;
                    continue;
                }

                if (jogosAceitos.Any(aceito => PossuiRepeticaoExcessiva(numerosJogo, aceito)))
                {
                    JogosCaixa.JogosSimilares.Add(string.Join(",", numerosJogo));
                    tentativasSemNovoJogo++;
                    continue;
                }

                jogosAceitos.Add(numerosJogo);
                JogosCaixa.JogosDaSorte.Add(string.Join(",", numerosJogo));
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

        /// <summary>
        /// Relação entre a quantidade de dezenas do jogo e a média de dezenas dos sorteios
        /// do histórico (ex.: jogo de 15 dezenas sobre sorteios de 5 dezenas = 3).
        /// </summary>
        private decimal CalcularFatorTamanhoJogo(List<List<int>> historico)
        {
            var dezenasJogo = JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher;
            var totalSorteios = historico.Count;
            var totalDezenasSorteios = historico.Sum(h => h.Count);

            if (dezenasJogo <= 0 || totalSorteios == 0 || totalDezenasSorteios == 0) return 1;

            var mediaDezenasSorteio = (decimal)totalDezenasSorteios / totalSorteios;

            return dezenasJogo / mediaDezenasSorteio;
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

        private bool JogoValido(List<int> numeros)
        {
            return JogoEstaNaSequenciaMaximaEMinima(numeros) &&
                   !ParImparInvalido(numeros) &&
                   !ColunaDezenaInvalida(numeros);
        }

        private bool PossuiRepeticaoExcessiva(List<int> numerosJogo, List<int> numerosOutro)
        {
            var totalRepetidos = numerosJogo.Intersect(numerosOutro).Count();
            return totalRepetidos > JogosCaixa.QuantidadeDezenasRepetidasSemPremio;
        }

        private bool JogoEstaNaSequenciaMaximaEMinima(List<int> numeros)
        {
            var maiorSequencia = CalcularMaiorSequencia(numeros);
            return maiorSequencia >= JogosCaixa.TotalEmSequenciaMinima &&
                   maiorSequencia <= JogosCaixa.TotalEmSequenciaMaxima;
        }

        /// <summary>
        /// Compara o percentual de dezenas pares do jogo com a faixa observada no histórico.
        /// </summary>
        private bool ParImparInvalido(List<int> numeros)
        {
            var total = numeros.Count;

            if (total == 0) return true;

            var percentualPar = numeros.Count(n => n % 2 == 0) * 100m / total;

            return percentualPar < _percentualParMinimo || percentualPar > _percentualParMaximo;
        }

        /// <summary>
        /// Compara a quantidade de dezenas de cada coluna de dezena (1-9, 10-19, ...)
        /// com a faixa observada no histórico.
        /// </summary>
        private bool ColunaDezenaInvalida(List<int> numeros)
        {
            var minimos = JogosCaixa.MinimoDezenasPorColuna;
            var maximos = JogosCaixa.MaximoDezenasPorColuna;

            if (minimos == null || maximos == null || minimos.Count == 0) return false;

            var contagens = CalcularIncidenciaDezenaDoJogo(numeros);

            foreach (var coluna in minimos.Keys)
            {
                if (!maximos.TryGetValue(coluna, out var maximo)) continue;

                contagens.TryGetValue(coluna, out var quantidade);

                if (quantidade < minimos[coluna] || quantidade > maximo)
                    return true;
            }

            // coluna de dezena que nunca apareceu no histórico considerado
            return contagens.Keys.Any(coluna => !minimos.ContainsKey(coluna));
        }

        private void CarregarHistoricoSequenciaMaximaMinima(List<List<int>> historico)
        {
            var sequencias = Enumerable.Range(1, JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher - 1)
                                       .ToDictionary(i => i, i => 0);

            foreach (var jogo in historico)
            {
                var maiorSequencia = CalcularMaiorSequencia(jogo);

                if (maiorSequencia > 0)
                    sequencias[maiorSequencia] = sequencias.TryGetValue(maiorSequencia, out var totalSequencia)
                        ? totalSequencia + 1
                        : 1;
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

        private void CarregarHistoricoPercentualParImpar(List<List<int>> historico)
        {
            var percentuais = new List<decimal>();

            foreach (var jogo in historico)
            {
                if (jogo.Count == 0) continue;

                var pares = jogo.Count(n => n % 2 == 0);
                var percentual = (pares * 100m) / jogo.Count;
                percentuais.Add(percentual);
            }

            JogosCaixa.PercentuaisParHistorico = percentuais;
        }

        /// <summary>
        /// Faixa de percentual de dezenas pares que cobre a maior parte do histórico.
        /// Substitui a antiga faixa fixa de 30% a 70%.
        /// </summary>
        private void CarregarFaixaPercentualParImpar()
        {
            var percentuais = JogosCaixa.PercentuaisParHistorico;

            if (percentuais == null || !percentuais.Any())
            {
                _percentualParMinimo = 0;
                _percentualParMaximo = 100;
                return;
            }

            var frequencias = percentuais.GroupBy(p => p).ToDictionary(g => g.Key, g => g.Count());

            CalcularFaixaDeValores(frequencias, percentuais.Count, out var minimo, out var maximo);

            _percentualParMinimo = minimo;
            _percentualParMaximo = maximo;
        }

        private void CarregarIncidenciaRepeticaoColunaDezena(List<List<int>> historico)
        {
            var totais = new Dictionary<int, int>();
            var frequencias = new Dictionary<int, Dictionary<int, int>>();

            foreach (var jogo in historico)
            {
                totais = CalcularIncidenciaDezena(jogo, totais);

                foreach (var contagem in CalcularIncidenciaDezenaDoJogo(jogo))
                {
                    if (!frequencias.TryGetValue(contagem.Key, out var frequencia))
                    {
                        frequencia = new Dictionary<int, int>();
                        frequencias[contagem.Key] = frequencia;
                    }

                    frequencia[contagem.Value] = frequencia.TryGetValue(contagem.Value, out var total) ? total + 1 : 1;
                }
            }

            JogosCaixa.RepeticoesColunaDezena = totais;
            JogosCaixa.MinimoDezenasPorColuna = new Dictionary<int, int>();
            JogosCaixa.MaximoDezenasPorColuna = new Dictionary<int, int>();

            var totalJogos = historico.Count;

            foreach (var coluna in frequencias)
            {
                // sorteios que não tem dezena na coluna entram como zero
                var comAusentes = new Dictionary<int, int>(coluna.Value);
                var ausentes = totalJogos - coluna.Value.Values.Sum();

                if (ausentes > 0)
                    comAusentes[0] = comAusentes.TryGetValue(0, out var zeros) ? zeros + ausentes : ausentes;

                CalcularFaixaDeValores(comAusentes, totalJogos, out var minimo, out var maximo);

                var minimoProjetado = Math.Max(0, (int)Math.Floor(minimo * _fatorTamanhoJogo));
                var maximoProjetado = Math.Max(minimoProjetado, (int)Math.Ceiling(maximo * _fatorTamanhoJogo));

                JogosCaixa.MinimoDezenasPorColuna[coluna.Key] = minimoProjetado;
                JogosCaixa.MaximoDezenasPorColuna[coluna.Key] = maximoProjetado;
            }
        }

        private Dictionary<int, int> CalcularIncidenciaDezena(List<int> numeros, Dictionary<int, int> totais = null)
        {
            if (totais == null || !totais.Any())
            {
                totais = Enumerable.Range(0, 10).ToDictionary(i => i, i => 0);
            }

            foreach (var numero in numeros)
            {
                totais[ColunaDezena(numero)]++;
            }

            return totais;
        }

        /// <summary>
        /// Quantidade de dezenas que um jogo tem em cada coluna de dezena (1-9, 10-19, ...).
        /// </summary>
        private static Dictionary<int, int> CalcularIncidenciaDezenaDoJogo(List<int> numeros)
        {
            var contagens = new Dictionary<int, int>();

            foreach (var numero in numeros)
            {
                var coluna = ColunaDezena(numero);
                contagens[coluna] = contagens.TryGetValue(coluna, out var atual) ? atual + 1 : 1;
            }

            return contagens;
        }

        private static int ColunaDezena(int numero)
        {
            return numero <= 9 ? 0 : int.Parse(numero.ToString()[0].ToString());
        }

        /// <summary>
        /// Monta a faixa (mínimo e máximo) que cobre a maior parte das ocorrências do histórico.
        /// </summary>
        private static void CalcularFaixaDeValores<T>(Dictionary<T, int> frequencias, int total, out T minimo, out T maximo)
        {
            var selecionados = new List<T>();
            var soma = 0;

            foreach (var item in frequencias.OrderByDescending(x => x.Value))
            {
                soma += item.Value;
                selecionados.Add(item.Key);

                if (total > 0 && (soma * 100 / total) > PercentualCoberturaHistorico)
                    break;
            }

            minimo = selecionados.Min();
            maximo = selecionados.Max();
        }

        private void CarregarSequenciaMaximaEMinima()
        {
            var totalJogos = JogosCaixa.HistoricoSequenciaJogo.Values.Sum();
            var percentualAlvo = JogosCaixa.TipoConcurso == Enuns.TipoConcurso.DiaDeSorte ? 95 : PercentualCoberturaHistorico;

            var sequenciasValidas = new List<int>();
            var somaAcumulada = 0;

            foreach (var item in JogosCaixa.HistoricoSequenciaJogo.OrderByDescending(x => x.Value))
            {
                somaAcumulada += item.Value;
                sequenciasValidas.Add(item.Key);

                if (totalJogos > 0 && (somaAcumulada * 100 / totalJogos) > percentualAlvo)
                    break;
            }

            if (!sequenciasValidas.Any())
            {
                JogosCaixa.TotalEmSequenciaMinima = 1;
                JogosCaixa.TotalEmSequenciaMaxima = Math.Max(1, JogosCaixa.QuantidadeDezenasJogoMaximoNumerosEscolher);
                return;
            }

            var minimo = (int)Math.Floor(sequenciasValidas.Min() * _fatorTamanhoJogo);
            var maximo = (int)Math.Ceiling(sequenciasValidas.Max() * _fatorTamanhoJogo);

            JogosCaixa.TotalEmSequenciaMinima = Math.Max(1, minimo);
            JogosCaixa.TotalEmSequenciaMaxima = Math.Max(JogosCaixa.TotalEmSequenciaMinima, maximo);
        }
    }
}
