using BolaoBigode.Domain.Jogos;
using BolaoBigode.Domain.Loterias;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Services.Geracao
{
    /// <summary>
    /// Gera jogos simples (ex.: 6 dezenas na Mega-Sena, 5 na Quina) com o
    /// perfil estatístico do histórico da loteria: frequência, atraso e
    /// afinidade das dezenas, soma, paridade, faixas e sequências. Nenhum jogo
    /// se repete na mesma geração nem é igual a uma combinação já sorteada.
    /// </summary>
    public class GeradorPorPerfil
    {
        private const int MaxTentativasNivel0 = 400;
        private const int MaxTentativasNivel1 = 400;
        private const int MaxTentativasNivel2 = 400;
        private const int MaxPorFaixaNivel0 = 2;
        private const int MaxPorFaixaNivel1 = 3;
        private const double PesoAfinidade = 0.30;
        private const int MaxRepeticoesUltimoSorteio = 2;
        private const int MaxSequencia = 3;

        private readonly IJogosCaixa _configuracao;
        private readonly List<IReadOnlyList<int>> _historico;
        private readonly HashSet<string> _combinacoesHistoricas;
        private readonly List<int> _fixos;
        private readonly HashSet<int> _excluidos;
        private readonly Random _random;
        private readonly int _dezenasPorJogo;
        private readonly int _dezenaMinima;
        private readonly int _dezenaMaxima;
        private readonly int _quantidadeFaixas;
        private readonly int _minImpares;
        private readonly int _maxImpares;
        private readonly int _maxRepeticoesUltimoSorteio;
        private readonly int _maxSequencia;
        private readonly string _nomeLoteria;

        public GeradorPorPerfil(
            IJogosCaixa configuracao,
            IEnumerable<IEnumerable<int>> historico,
            IEnumerable<string> combinacoesHistoricas,
            Random random = null)
        {
            _configuracao = configuracao ?? throw new ArgumentNullException(nameof(configuracao));
            _random = random ?? Random.Shared;
            _nomeLoteria = CatalogoLoterias.Existe(configuracao.TipoConcurso)
                ? CatalogoLoterias.Obter(configuracao.TipoConcurso).Nome
                : "loteria";
            _dezenaMinima = configuracao.DezenaMinimaPossivel;
            _dezenaMaxima = configuracao.DezenaMaximaPossivel;
            _dezenasPorJogo = configuracao.QuantidadeDezenasJogoMaximoNumerosEscolher;
            _quantidadeFaixas = ((_dezenaMaxima - _dezenaMinima) / 10) + 1;
            _minImpares = Math.Max(1, (int)Math.Round(_dezenasPorJogo / 3d));
            _maxImpares = Math.Min(Math.Max(1, _dezenasPorJogo - 1), (int)Math.Round(_dezenasPorJogo * 2d / 3d));
            _maxRepeticoesUltimoSorteio = Math.Max(
                MaxRepeticoesUltimoSorteio,
                (int)Math.Ceiling(2d * _dezenasPorJogo / 6d));
            _maxSequencia = Math.Max(MaxSequencia, (int)Math.Ceiling(_dezenasPorJogo / 2d));

            _excluidos = new HashSet<int>((configuracao.NumerosIgnorarJogo ?? new List<int>())
                .Where(numero => numero >= _dezenaMinima && numero <= _dezenaMaxima));

            _fixos = (configuracao.NumerosUsarNoJogo ?? new List<int>())
                .Distinct()
                .ToList();

            _combinacoesHistoricas = combinacoesHistoricas == null
                ? new HashSet<string>()
                : new HashSet<string>(combinacoesHistoricas);

            _historico = NormalizarHistorico(historico, configuracao.QuantidadeDezenasSorteadasEmConcurso);

            ValidarConfiguracao();

            Perfil = new PerfilHistorico(
                _historico,
                _dezenaMinima,
                _dezenaMaxima,
                configuracao.QuantidadeDezenasSorteadasEmConcurso,
                _dezenasPorJogo);
        }

        public PerfilHistorico Perfil { get; }

        /// <summary>
        /// Gera exatamente <see cref="IJogosCaixa.TotalJogosEnviar"/> jogos.
        /// Se os parâmetros tornarem a geração impossível, lança uma exceção de
        /// negócio com mensagem apropriada para o usuário.
        /// </summary>
        public List<string> Gerar()
        {
            var total = _configuracao.TotalJogosEnviar ?? 0;

            if (total <= 0)
            {
                return new List<string>();
            }

            var jogos = new List<string>(total);
            var chavesGeradas = new HashSet<string>(StringComparer.Ordinal);

            for (var indice = 0; indice < total; indice++)
            {
                var jogo = GerarJogo(chavesGeradas);

                if (jogo == null)
                {
                    throw new InvalidOperationException(
                        $"Não foi possível gerar o jogo {indice + 1} de {total}. " +
                        "Verifique os números fixados/excluídos ou reduza a quantidade de jogos.");
                }

                chavesGeradas.Add(CombinacaoHelper.ObterChave(jogo));
                jogos.Add(string.Join(",", jogo));
            }

            return jogos;
        }

        private List<IReadOnlyList<int>> NormalizarHistorico(
            IEnumerable<IEnumerable<int>> historico,
            int dezenasPorSorteio)
        {
            var resultado = new List<IReadOnlyList<int>>();

            if (historico == null)
            {
                return resultado;
            }

            foreach (var jogo in historico)
            {
                if (jogo == null)
                {
                    continue;
                }

                var dezenas = jogo.ToList();

                if (dezenas.Count != dezenasPorSorteio ||
                    dezenas.Distinct().Count() != dezenasPorSorteio ||
                    dezenas.Any(numero => numero < _dezenaMinima || numero > _dezenaMaxima))
                {
                    continue;
                }

                resultado.Add(dezenas.OrderBy(numero => numero).ToList());
            }

            return resultado;
        }

        private List<int> GerarJogo(HashSet<string> chavesGeradas)
        {
            for (var tentativa = 0; tentativa < MaxTentativasNivel0; tentativa++)
            {
                var jogo = TentarGerarJogo(0, chavesGeradas);

                if (jogo != null)
                {
                    return jogo;
                }
            }

            for (var tentativa = 0; tentativa < MaxTentativasNivel1; tentativa++)
            {
                var jogo = TentarGerarJogo(1, chavesGeradas);

                if (jogo != null)
                {
                    return jogo;
                }
            }

            for (var tentativa = 0; tentativa < MaxTentativasNivel2; tentativa++)
            {
                var jogo = TentarGerarJogo(2, chavesGeradas);

                if (jogo != null)
                {
                    return jogo;
                }
            }

            return null;
        }

        /// <summary>
        /// Monta um candidato. O nível 0 aplica o perfil completo; o nível 1
        /// amplia soma/paridade e o nível 2 mantém apenas as regras obrigatórias.
        /// </summary>
        private List<int> TentarGerarJogo(int nivel, HashSet<string> chavesGeradas)
        {
            var maxPorFaixa = nivel switch
            {
                0 => MaxPorFaixaNivel0,
                1 => MaxPorFaixaNivel1,
                _ => _dezenasPorJogo
            };

            var jogo = new List<int>(_fixos);
            var selecionados = new HashSet<int>(_fixos);
            var contagemFaixas = new int[_quantidadeFaixas];

            foreach (var numero in _fixos)
            {
                if (numero < _dezenaMinima || numero > _dezenaMaxima || _excluidos.Contains(numero))
                {
                    return null;
                }

                contagemFaixas[Faixa(numero)]++;
            }

            if (contagemFaixas.Any(quantidade => quantidade > maxPorFaixa))
            {
                return null;
            }

            var elegiveis = Enumerable.Range(_dezenaMinima, _dezenaMaxima - _dezenaMinima + 1)
                                      .Where(numero => !_excluidos.Contains(numero))
                                      .ToList();

            while (jogo.Count < _dezenasPorJogo)
            {
                var candidatos = new List<int>();
                var pesos = new List<double>();

                foreach (var numero in elegiveis)
                {
                    if (selecionados.Contains(numero))
                    {
                        continue;
                    }

                    var faixa = Faixa(numero);

                    if (contagemFaixas[faixa] >= maxPorFaixa)
                    {
                        continue;
                    }

                    candidatos.Add(numero);
                    pesos.Add(CalcularPeso(numero, selecionados));
                }

                if (candidatos.Count == 0)
                {
                    return null;
                }

                var escolhido = EscolherPonderado(candidatos, pesos);
                jogo.Add(escolhido);
                selecionados.Add(escolhido);
                contagemFaixas[Faixa(escolhido)]++;
            }

            var ordenado = jogo.OrderBy(numero => numero).ToList();

            return PerfilValido(ordenado, nivel, chavesGeradas)
                ? ordenado
                : null;
        }

        private double CalcularPeso(int dezena, HashSet<int> selecionados)
        {
            var peso = Perfil.PesoHistorico(dezena);

            if (selecionados.Count > 0)
            {
                peso *= 1 + (PesoAfinidade * Perfil.AfinidadeNormalizada(dezena, selecionados));
            }

            return Math.Max(0.01, peso);
        }

        private int EscolherPonderado(IReadOnlyList<int> candidatos, IReadOnlyList<double> pesos)
        {
            var total = pesos.Sum();

            if (total <= 0)
            {
                return candidatos[_random.Next(candidatos.Count)];
            }

            var alvo = _random.NextDouble() * total;

            for (var indice = 0; indice < candidatos.Count; indice++)
            {
                alvo -= pesos[indice];

                if (alvo <= 0)
                {
                    return candidatos[indice];
                }
            }

            return candidatos[candidatos.Count - 1];
        }

        private bool PerfilValido(
            IReadOnlyList<int> jogo,
            int nivel,
            HashSet<string> chavesGeradas)
        {
            if (jogo.Count != _dezenasPorJogo ||
                jogo.Distinct().Count() != _dezenasPorJogo ||
                jogo.Any(numero => numero < _dezenaMinima || numero > _dezenaMaxima || _excluidos.Contains(numero)))
            {
                return false;
            }

            if (_fixos.Any(numero => !jogo.Contains(numero)))
            {
                return false;
            }

            var chave = CombinacaoHelper.ObterChave(jogo);

            if (_combinacoesHistoricas.Contains(chave) || chavesGeradas.Contains(chave))
            {
                return false;
            }

            if (!SomaPermitida(jogo, nivel) ||
                !ImparesPermitidos(jogo, nivel) ||
                CalcularMaiorSequencia(jogo) > _maxSequencia ||
                jogo.Intersect(Perfil.UltimoSorteio).Count() > _maxRepeticoesUltimoSorteio ||
                !FaixasPermitidas(jogo, nivel))
            {
                return false;
            }

            return true;
        }

        private bool SomaPermitida(IReadOnlyList<int> jogo, int nivel)
        {
            var soma = jogo.Sum();

            return nivel switch
            {
                0 => soma >= Perfil.SomaMinima && soma <= Perfil.SomaMaxima,
                1 => soma >= Perfil.SomaMinimaAbsoluta && soma <= Perfil.SomaMaximaAbsoluta,
                _ => true
            };
        }

        private bool ImparesPermitidos(IReadOnlyList<int> jogo, int nivel)
        {
            var impares = jogo.Count(numero => numero % 2 != 0);

            return nivel switch
            {
                0 => impares >= _minImpares && impares <= _maxImpares,
                1 => impares >= 1 && impares <= Math.Max(1, jogo.Count - 1),
                _ => true
            };
        }

        private bool FaixasPermitidas(IReadOnlyList<int> jogo, int nivel)
        {
            var maxPorFaixa = nivel switch
            {
                0 => MaxPorFaixaNivel0,
                1 => MaxPorFaixaNivel1,
                _ => _dezenasPorJogo
            };

            var contagemFaixas = new int[_quantidadeFaixas];

            foreach (var numero in jogo)
            {
                contagemFaixas[Faixa(numero)]++;
            }

            return contagemFaixas.All(quantidade => quantidade <= maxPorFaixa);
        }

        private int Faixa(int numero)
        {
            return (numero - _dezenaMinima) / 10;
        }

        private static int CalcularMaiorSequencia(IReadOnlyList<int> dezenas)
        {
            var maiorSequencia = 1;
            var sequenciaAtual = 1;

            for (var indice = 1; indice < dezenas.Count; indice++)
            {
                if (dezenas[indice] == dezenas[indice - 1] + 1)
                {
                    sequenciaAtual++;

                    if (sequenciaAtual > maiorSequencia)
                    {
                        maiorSequencia = sequenciaAtual;
                    }
                }
                else
                {
                    sequenciaAtual = 1;
                }
            }

            return maiorSequencia;
        }

        private void ValidarConfiguracao()
        {
            if (_dezenasPorJogo <= 0)
            {
                throw new InvalidOperationException(
                    "A quantidade de dezenas por jogo deve ser maior que zero.");
            }

            if (_dezenasPorJogo > (_dezenaMaxima - _dezenaMinima + 1))
            {
                throw new InvalidOperationException(
                    $"A quantidade de dezenas por jogo é maior que o intervalo disponível da {_nomeLoteria}.");
            }

            if (_historico.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Não há sorteios válidos no período informado para gerar os jogos da {_nomeLoteria}.");
            }

            if (_fixos.Count > _dezenasPorJogo)
            {
                throw new InvalidOperationException(
                    "A quantidade de números fixados em 'Utilizar números' é maior que a quantidade de dezenas do jogo.");
            }

            foreach (var numero in _fixos)
            {
                if (numero < _dezenaMinima || numero > _dezenaMaxima)
                {
                    throw new InvalidOperationException(
                        $"O número {numero} informado em 'Utilizar números' não pertence ao intervalo da {_nomeLoteria}.");
                }

                if (_excluidos.Contains(numero))
                {
                    throw new InvalidOperationException(
                        $"O número {numero} não pode ser utilizado e excluído ao mesmo tempo.");
                }
            }

            var disponiveis = (_dezenaMaxima - _dezenaMinima + 1) - _excluidos.Count;

            if (disponiveis < _dezenasPorJogo)
            {
                throw new InvalidOperationException(
                    "A quantidade de números excluídos torna impossível montar os jogos solicitados.");
            }
        }
    }
}
