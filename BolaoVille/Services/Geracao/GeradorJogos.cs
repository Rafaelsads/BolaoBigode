using BolaoVille.Data;
using BolaoVille.Domain;
using BolaoVille.Domain.Jogos;
using BolaoVille.Domain.Loterias;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Services.Geracao
{
    /// <summary>
    /// Gera jogos das loterias da Caixa a partir das estatísticas do histórico
    /// (sequências, proporção de pares e distribuição por coluna de dezena).
    /// Mega-Sena e Quina usam o gerador por perfil (<see cref="GeradorPorPerfil"/>):
    /// jogos simples, semelhantes ao histórico e nunca iguais a um sorteio anterior.
    /// </summary>
    /// <remarks>
    /// Guarda estado durante a execução de <see cref="Gerar"/>; por isso é
    /// registrado como <c>Transient</c> e não deve ser compartilhado entre threads.
    /// </remarks>
    public class GeradorJogos
    {
        /// <summary>Tentativas consecutivas sem jogo novo antes de desistir (evita loop infinito).</summary>
        private const int MaxTentativasSemNovoJogo = 1000;

        /// <summary>Cobertura mínima do histórico usada para montar as faixas de valores aceitas.</summary>
        private const int PercentualCoberturaHistorico = 85;

        private readonly IHistoricoSorteiosRepository _historico;
        private readonly Random _random;

        private IJogosCaixa _jogo;
        private decimal _percentualParMinimo;
        private decimal _percentualParMaximo;

        /// <summary>
        /// Relação entre a quantidade de dezenas do jogo e a média de dezenas dos
        /// sorteios. As faixas estatísticas vêm dos sorteios e precisam ser
        /// projetadas para o tamanho do jogo gerado.
        /// </summary>
        private decimal _fatorTamanhoJogo;

        public GeradorJogos(IHistoricoSorteiosRepository historico, Random random = null)
        {
            _historico = historico ?? throw new ArgumentNullException(nameof(historico));
            _random = random ?? Random.Shared;
        }

        /// <summary>Gera os jogos conforme os parâmetros informados.</summary>
        /// <exception cref="InvalidOperationException">Regra de negócio não atendida (mensagem para o usuário).</exception>
        /// <exception cref="FormatException">Lista de números em formato inválido.</exception>
        public JogosCaixa Gerar(IJogosCaixa parametros)
        {
            ArgumentNullException.ThrowIfNull(parametros);

            var jogo = CriarConfiguracao(parametros);
            jogo.NumerosIgnorarJogo = ListaNumeros.Ler(parametros.NumerosIgnorarJogoView);
            jogo.NumerosUsarNoJogo = ListaNumeros.Ler(parametros.NumerosUsarNoJogoView);
            // Os favoritos vão todos e contam no total pedido: só o que falta é gerado.
            var total = Math.Max(parametros.TotalJogosEnviar ?? 0, jogo.JogosFavoritos.Count);
            jogo.TotalJogosEnviar = total - jogo.JogosFavoritos.Count;
            jogo.ConsiderarDe = Math.Max(0, parametros.ConsiderarDe ?? 0);
            jogo.ConsiderarAte = parametros.ConsiderarAte ?? 100;

            _jogo = jogo;
            _percentualParMinimo = 0;
            _percentualParMaximo = 100;
            _fatorTamanhoJogo = 1;

            ValidarParametros();

            var historicoSorteios = ObterHistoricoSorteios();

            _fatorTamanhoJogo = CalcularFatorTamanhoJogo(historicoSorteios);

            CarregarHistoricoSequenciaMaximaMinima(historicoSorteios);
            CarregarSequenciaMaximaEMinima();
            CarregarHistoricoPercentualParImpar(historicoSorteios);
            CarregarFaixaPercentualParImpar();
            CarregarIncidenciaRepeticaoColunaDezena(historicoSorteios);

            if (UsaGeradorPorPerfil(jogo.TipoConcurso))
            {
                GerarJogosPorPerfil(historicoSorteios);
            }
            else
            {
                GerarJogos(historicoSorteios);
            }

            jogo.JogosDaSorte.InsertRange(0, jogo.JogosFavoritos);
            jogo.TotalJogosEnviar = total;

            return jogo;
        }

        /// <summary>Loterias cujos jogos seguem o perfil estatístico do histórico.</summary>
        public static bool UsaGeradorPorPerfil(TipoConcurso tipo) =>
            tipo is TipoConcurso.MegaSena or TipoConcurso.Quina;

        private static JogosCaixa CriarConfiguracao(IJogosCaixa parametros) => parametros.TipoConcurso switch
        {
            TipoConcurso.TimeMania => new JogoTimeMania(parametros),
            TipoConcurso.MegaSena => new JogoMegaSena(parametros),
            TipoConcurso.DuplaSena => new JogoDuplaSena(parametros),
            TipoConcurso.LotoFacil => new JogoLotoFacil(parametros),
            TipoConcurso.DiaDeSorte => new JogoDiaDeSorte(parametros),
            TipoConcurso.Quina => new JogoQuina(parametros),
            _ => throw new InvalidOperationException("Modalidade de loteria não suportada.")
        };

        private void ValidarParametros()
        {
            if (_jogo.ConsiderarAte < _jogo.ConsiderarDe)
            {
                throw new InvalidOperationException("\"Considerar até\" deve ser maior ou igual a \"Considerar de\".");
            }

            var disponiveis = _jogo.DezenaMaximaPossivel - _jogo.DezenaMinimaPossivel + 1
                - _jogo.NumerosIgnorarJogo.Count(n => n >= _jogo.DezenaMinimaPossivel && n <= _jogo.DezenaMaximaPossivel);

            if (disponiveis < _jogo.QuantidadeDezenasJogoMaximoNumerosEscolher)
            {
                throw new InvalidOperationException("Os números excluídos tornam impossível a montagem de um jogo.");
            }

            foreach (var numero in _jogo.NumerosUsarNoJogo)
            {
                if (numero < _jogo.DezenaMinimaPossivel || numero > _jogo.DezenaMaximaPossivel)
                {
                    throw new InvalidOperationException(
                        $"O número {numero} informado em \"Utilizar números\" está fora do intervalo " +
                        $"{_jogo.DezenaMinimaPossivel} a {_jogo.DezenaMaximaPossivel}.");
                }

                if (_jogo.NumerosIgnorarJogo.Contains(numero))
                {
                    throw new InvalidOperationException(
                        $"O número {numero} não pode ser utilizado e excluído ao mesmo tempo.");
                }
            }
        }

        /// <summary>
        /// Mega-Sena e Quina: frequência, atraso e afinidade dos pares do
        /// histórico, respeitando o perfil estatístico e nunca repetindo uma
        /// combinação já sorteada.
        /// </summary>
        private void GerarJogosPorPerfil(List<List<int>> historicoSorteios)
        {
            _jogo.JogosDaSorte = new List<string>();
            _jogo.JogosSimilares = new List<string>();

            if (historicoSorteios.Count == 0)
            {
                return;
            }

            // Um favorito já vai na lista: não pode ser gerado de novo.
            var favoritos = _jogo.JogosFavoritos.Select(j => CombinacaoHelper.ObterChave(ListaNumeros.Ler(j)));
            var bloqueadas = _historico.ObterCombinacoesHistoricas().Concat(favoritos);

            var gerador = new GeradorPorPerfil(_jogo, historicoSorteios, bloqueadas, _random);
            _jogo.JogosDaSorte = gerador.Gerar();
        }

        /// <summary>
        /// Gera os jogos e valida cada candidato. Reprovados são descartados e a
        /// geração continua até atingir o total pedido ou esgotar as tentativas.
        /// </summary>
        private void GerarJogos(List<List<int>> historicoSorteios)
        {
            _jogo.JogosDaSorte = new List<string>();
            _jogo.JogosSimilares = new List<string>();

            if (historicoSorteios.Count == 0)
            {
                return;
            }

            ValidarGeracaoPossivel(historicoSorteios);

            // Os gerados também não podem ser parecidos demais com os favoritos.
            var jogosAceitos = _jogo.JogosFavoritos.Select(ListaNumeros.Ler).ToList();
            var tentativasSemNovoJogo = 0;

            while (_jogo.JogosDaSorte.Count < _jogo.TotalJogosEnviar &&
                   tentativasSemNovoJogo < MaxTentativasSemNovoJogo)
            {
                var numerosJogo = GerarJogoAleatorio(historicoSorteios);

                if (!JogoValido(numerosJogo))
                {
                    tentativasSemNovoJogo++;
                    continue;
                }

                if (jogosAceitos.Any(aceito => PossuiRepeticaoExcessiva(numerosJogo, aceito)))
                {
                    _jogo.JogosSimilares.Add(string.Join(",", numerosJogo));
                    tentativasSemNovoJogo++;
                    continue;
                }

                jogosAceitos.Add(numerosJogo);
                _jogo.JogosDaSorte.Add(string.Join(",", numerosJogo));
                tentativasSemNovoJogo = 0;
            }
        }

        private void ValidarGeracaoPossivel(List<List<int>> historico)
        {
            var maxDezenas = _jogo.QuantidadeDezenasJogoMaximoNumerosEscolher;
            var fixos = _jogo.NumerosUsarNoJogo;

            if (fixos.Count > maxDezenas)
            {
                throw new InvalidOperationException(
                    "A quantidade de números fixados em \"Utilizar números\" é maior que a quantidade de dezenas do jogo.");
            }

            var disponiveis = historico.SelectMany(h => h)
                                       .Distinct()
                                       .Count(n => !_jogo.NumerosIgnorarJogo.Contains(n) && !fixos.Contains(n));

            if (disponiveis < maxDezenas - fixos.Count)
            {
                throw new InvalidOperationException(
                    "Não há dezenas suficientes no histórico considerado para montar os jogos solicitados.");
            }
        }

        /// <summary>Sorteios da janela "Considerar de/até", ignorando linhas inválidas.</summary>
        private List<List<int>> ObterHistoricoSorteios()
        {
            var linhas = _historico.ObterLinhas(_jogo.TipoConcurso);
            var resultado = new List<List<int>>();
            var inicio = _jogo.ConsiderarDe.GetValueOrDefault();
            var fim = Math.Min(_jogo.ConsiderarAte.GetValueOrDefault(), linhas.Count - 1);

            for (var i = inicio; i <= fim; i++)
            {
                try
                {
                    var numeros = ListaNumeros.Ler(linhas[i]);
                    numeros.Sort();
                    resultado.Add(numeros);
                }
                catch (FormatException)
                {
                    // Linha corrompida no arquivo de histórico: não entra nas estatísticas.
                }
            }

            return resultado;
        }

        /// <summary>Ex.: jogo de 15 dezenas sobre sorteios de 5 dezenas = 3.</summary>
        private decimal CalcularFatorTamanhoJogo(List<List<int>> historico)
        {
            var dezenasJogo = _jogo.QuantidadeDezenasJogoMaximoNumerosEscolher;
            var totalDezenasSorteios = historico.Sum(h => h.Count);

            if (dezenasJogo <= 0 || historico.Count == 0 || totalDezenasSorteios == 0)
            {
                return 1;
            }

            var mediaDezenasSorteio = (decimal)totalDezenasSorteios / historico.Count;
            return dezenasJogo / mediaDezenasSorteio;
        }

        private List<int> GerarJogoAleatorio(List<List<int>> historico)
        {
            var numerosJogo = new List<int>(_jogo.NumerosUsarNoJogo);

            while (numerosJogo.Count < _jogo.QuantidadeDezenasJogoMaximoNumerosEscolher)
            {
                var dezenasSorteadas = historico[_random.Next(historico.Count)];
                var numSelecionado = dezenasSorteadas[_random.Next(dezenasSorteadas.Count)];

                if (!_jogo.NumerosIgnorarJogo.Contains(numSelecionado) && !numerosJogo.Contains(numSelecionado))
                {
                    numerosJogo.Add(numSelecionado);
                }
            }

            numerosJogo.Sort();
            return numerosJogo;
        }

        private bool JogoValido(List<int> numeros) =>
            JogoEstaNaSequenciaMaximaEMinima(numeros) &&
            !ParImparInvalido(numeros) &&
            !ColunaDezenaInvalida(numeros);

        private bool PossuiRepeticaoExcessiva(List<int> numerosJogo, List<int> numerosOutro) =>
            numerosJogo.Intersect(numerosOutro).Count() > _jogo.QuantidadeDezenasRepetidasSemPremio;

        private bool JogoEstaNaSequenciaMaximaEMinima(List<int> numeros)
        {
            var maiorSequencia = CalcularMaiorSequencia(numeros);
            return maiorSequencia >= _jogo.TotalEmSequenciaMinima &&
                   maiorSequencia <= _jogo.TotalEmSequenciaMaxima;
        }

        /// <summary>Compara o percentual de pares do jogo com a faixa observada no histórico.</summary>
        private bool ParImparInvalido(List<int> numeros)
        {
            if (numeros.Count == 0)
            {
                return true;
            }

            var percentualPar = numeros.Count(n => n % 2 == 0) * 100m / numeros.Count;
            return percentualPar < _percentualParMinimo || percentualPar > _percentualParMaximo;
        }

        /// <summary>Compara a quantidade de dezenas por coluna (1-9, 10-19, ...) com o histórico.</summary>
        private bool ColunaDezenaInvalida(List<int> numeros)
        {
            var minimos = _jogo.MinimoDezenasPorColuna;
            var maximos = _jogo.MaximoDezenasPorColuna;

            if (minimos == null || maximos == null || minimos.Count == 0)
            {
                return false;
            }

            var contagens = ContarPorColuna(numeros);

            foreach (var coluna in minimos.Keys)
            {
                if (!maximos.TryGetValue(coluna, out var maximo))
                {
                    continue;
                }

                contagens.TryGetValue(coluna, out var quantidade);

                if (quantidade < minimos[coluna] || quantidade > maximo)
                {
                    return true;
                }
            }

            // Coluna de dezena que nunca apareceu no histórico considerado.
            return contagens.Keys.Any(coluna => !minimos.ContainsKey(coluna));
        }

        private void CarregarHistoricoSequenciaMaximaMinima(List<List<int>> historico)
        {
            var sequencias = Enumerable.Range(1, Math.Max(1, _jogo.QuantidadeDezenasJogoMaximoNumerosEscolher - 1))
                                       .ToDictionary(i => i, _ => 0);

            foreach (var jogo in historico)
            {
                var maiorSequencia = CalcularMaiorSequencia(jogo);

                if (maiorSequencia > 0)
                {
                    sequencias[maiorSequencia] = sequencias.TryGetValue(maiorSequencia, out var total) ? total + 1 : 1;
                }
            }

            _jogo.HistoricoSequenciaJogo = sequencias;
        }

        private static int CalcularMaiorSequencia(List<int> numeros)
        {
            if (numeros.Count == 0)
            {
                return 0;
            }

            var sequenciaAtual = 1;
            var maiorSequencia = 1;

            for (var i = 1; i < numeros.Count; i++)
            {
                sequenciaAtual = numeros[i] == numeros[i - 1] + 1 ? sequenciaAtual + 1 : 1;
                maiorSequencia = Math.Max(maiorSequencia, sequenciaAtual);
            }

            return maiorSequencia;
        }

        private void CarregarHistoricoPercentualParImpar(List<List<int>> historico)
        {
            _jogo.PercentuaisParHistorico = historico
                .Where(jogo => jogo.Count > 0)
                .Select(jogo => jogo.Count(n => n % 2 == 0) * 100m / jogo.Count)
                .ToList();
        }

        /// <summary>Faixa de percentual de pares que cobre a maior parte do histórico.</summary>
        private void CarregarFaixaPercentualParImpar()
        {
            var percentuais = _jogo.PercentuaisParHistorico;

            if (percentuais == null || percentuais.Count == 0)
            {
                _percentualParMinimo = 0;
                _percentualParMaximo = 100;
                return;
            }

            var frequencias = percentuais.GroupBy(p => p).ToDictionary(g => g.Key, g => g.Count());
            CalcularFaixaDeValores(frequencias, percentuais.Count, out _percentualParMinimo, out _percentualParMaximo);
        }

        private void CarregarIncidenciaRepeticaoColunaDezena(List<List<int>> historico)
        {
            var totais = Enumerable.Range(0, 10).ToDictionary(i => i, _ => 0);
            var frequencias = new Dictionary<int, Dictionary<int, int>>();

            foreach (var jogo in historico)
            {
                foreach (var numero in jogo)
                {
                    var coluna = ColunaDezena(numero);
                    totais[coluna] = totais.TryGetValue(coluna, out var t) ? t + 1 : 1;
                }

                foreach (var contagem in ContarPorColuna(jogo))
                {
                    if (!frequencias.TryGetValue(contagem.Key, out var frequencia))
                    {
                        frequencia = new Dictionary<int, int>();
                        frequencias[contagem.Key] = frequencia;
                    }

                    frequencia[contagem.Value] = frequencia.TryGetValue(contagem.Value, out var total) ? total + 1 : 1;
                }
            }

            _jogo.RepeticoesColunaDezena = totais;
            _jogo.MinimoDezenasPorColuna = new Dictionary<int, int>();
            _jogo.MaximoDezenasPorColuna = new Dictionary<int, int>();

            var totalJogos = historico.Count;

            foreach (var coluna in frequencias)
            {
                // Sorteios sem dezena na coluna entram como zero.
                var comAusentes = new Dictionary<int, int>(coluna.Value);
                var ausentes = totalJogos - coluna.Value.Values.Sum();

                if (ausentes > 0)
                {
                    comAusentes[0] = comAusentes.TryGetValue(0, out var zeros) ? zeros + ausentes : ausentes;
                }

                CalcularFaixaDeValores(comAusentes, totalJogos, out var minimo, out var maximo);

                var minimoProjetado = Math.Max(0, (int)Math.Floor(minimo * _fatorTamanhoJogo));
                var maximoProjetado = Math.Max(minimoProjetado, (int)Math.Ceiling(maximo * _fatorTamanhoJogo));

                _jogo.MinimoDezenasPorColuna[coluna.Key] = minimoProjetado;
                _jogo.MaximoDezenasPorColuna[coluna.Key] = maximoProjetado;
            }
        }

        /// <summary>Quantidade de dezenas do jogo em cada coluna (1-9, 10-19, ...).</summary>
        private static Dictionary<int, int> ContarPorColuna(IEnumerable<int> numeros)
        {
            var contagens = new Dictionary<int, int>();

            foreach (var numero in numeros)
            {
                var coluna = ColunaDezena(numero);
                contagens[coluna] = contagens.TryGetValue(coluna, out var atual) ? atual + 1 : 1;
            }

            return contagens;
        }

        /// <summary>Coluna da dezena: 0 para 1-9, 1 para 10-19, e assim por diante.</summary>
        private static int ColunaDezena(int numero) => numero / 10;

        /// <summary>Faixa (mínimo e máximo) que cobre a maior parte das ocorrências do histórico.</summary>
        private static void CalcularFaixaDeValores<T>(Dictionary<T, int> frequencias, int total, out T minimo, out T maximo)
        {
            var selecionados = new List<T>();
            var soma = 0;

            foreach (var item in frequencias.OrderByDescending(x => x.Value))
            {
                soma += item.Value;
                selecionados.Add(item.Key);

                if (total > 0 && soma * 100 / total > PercentualCoberturaHistorico)
                {
                    break;
                }
            }

            minimo = selecionados.Min();
            maximo = selecionados.Max();
        }

        private void CarregarSequenciaMaximaEMinima()
        {
            var totalJogos = _jogo.HistoricoSequenciaJogo.Values.Sum();
            var percentualAlvo = _jogo.TipoConcurso == TipoConcurso.DiaDeSorte ? 95 : PercentualCoberturaHistorico;

            var sequenciasValidas = new List<int>();
            var somaAcumulada = 0;

            foreach (var item in _jogo.HistoricoSequenciaJogo.OrderByDescending(x => x.Value))
            {
                somaAcumulada += item.Value;
                sequenciasValidas.Add(item.Key);

                if (totalJogos > 0 && somaAcumulada * 100 / totalJogos > percentualAlvo)
                {
                    break;
                }
            }

            if (sequenciasValidas.Count == 0)
            {
                _jogo.TotalEmSequenciaMinima = 1;
                _jogo.TotalEmSequenciaMaxima = Math.Max(1, _jogo.QuantidadeDezenasJogoMaximoNumerosEscolher);
                return;
            }

            var minimo = (int)Math.Floor(sequenciasValidas.Min() * _fatorTamanhoJogo);
            var maximo = (int)Math.Ceiling(sequenciasValidas.Max() * _fatorTamanhoJogo);

            _jogo.TotalEmSequenciaMinima = Math.Max(1, minimo);
            _jogo.TotalEmSequenciaMaxima = Math.Max(_jogo.TotalEmSequenciaMinima, maximo);
        }
    }
}
