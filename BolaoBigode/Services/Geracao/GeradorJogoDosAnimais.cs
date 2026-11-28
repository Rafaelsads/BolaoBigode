using BolaoBigode.Data;
using BolaoBigode.Domain;
using BolaoBigode.Domain.Jogos;
using BolaoBigode.Domain.Loterias;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Services.Geracao
{
    /// <summary>Resultado da geração do Jogo dos Animais.</summary>
    public class ResultadoJogoDosAnimais
    {
        public JogoDosAnimais Jogo { get; init; }

        public IReadOnlyList<string> MilharHistorico { get; init; } = Array.Empty<string>();

        public IReadOnlyList<string> CentenaHistorico { get; init; } = Array.Empty<string>();
    }

    /// <summary>
    /// Gera milhares para o Jogo dos Animais deslocando os dígitos dos
    /// sorteios anteriores e descartando os que já saíram.
    /// </summary>
    /// <remarks>
    /// TODO (fase 2): revisar o modelo estatístico. Os dígitos são ordenados e
    /// não se repetem, enquanto no sorteio real a milhar é posicional.
    /// </remarks>
    public class GeradorJogoDosAnimais
    {
        /// <summary>Deslocamento aplicado a um dígito conforme a regra sorteada (0 = mantém).</summary>
        private static readonly int[] Deslocamentos = { 0, -1, -2, -3, -4, 1, 2, 3, 4 };

        private readonly IHistoricoSorteiosRepository _historico;
        private readonly Random _random;

        public GeradorJogoDosAnimais(IHistoricoSorteiosRepository historico, Random random = null)
        {
            _historico = historico ?? throw new ArgumentNullException(nameof(historico));
            _random = random ?? Random.Shared;
        }

        public ResultadoJogoDosAnimais Gerar(IJogosCaixa parametros)
        {
            ArgumentNullException.ThrowIfNull(parametros);

            var jogo = new JogoDosAnimais(parametros)
            {
                NumerosIgnorarJogo = ListaNumeros.Ler(parametros.NumerosIgnorarJogoView),
                NumerosUsarNoJogo = ListaNumeros.Ler(parametros.NumerosUsarNoJogoView),
                TotalJogosEnviar = parametros.TotalJogosEnviar ?? 0,
                ConsiderarDe = Math.Max(0, parametros.ConsiderarDe ?? 0),
                ConsiderarAte = parametros.ConsiderarAte ?? 100
            };

            if (jogo.ConsiderarAte < jogo.ConsiderarDe)
            {
                throw new InvalidOperationException("\"Considerar até\" deve ser maior ou igual a \"Considerar de\".");
            }

            var janela = _historico.ObterLinhas(TipoConcurso.JogoDosAnimais)
                                   .Skip(jogo.ConsiderarDe.Value)
                                   .Take(jogo.ConsiderarAte.Value - jogo.ConsiderarDe.Value + 1)
                                   .Distinct()
                                   .ToList();

            var milharHistorico = janela;
            var centenaHistorico = janela
                .Select(linha => linha.Split(','))
                .Where(itens => itens.Length >= 4)
                .Select(itens => string.Join(",", itens.Skip(itens.Length - 3)))
                .ToList();

            var jaSorteados = new HashSet<string>(milharHistorico);
            var gerados = new List<string>();

            foreach (var linha in janela)
            {
                List<int> digitos;
                try
                {
                    digitos = linha.Split(',').Select(int.Parse).ToList();
                }
                catch (FormatException)
                {
                    continue;
                }

                var milhar = GerarMilhar(jogo, digitos);

                if (milhar == null)
                {
                    continue;
                }

                var texto = string.Join(",", milhar);

                if (!jaSorteados.Contains(texto) && !gerados.Contains(texto))
                {
                    gerados.Add(texto);
                }
            }

            jogo.JogosDaSorte = gerados;

            return new ResultadoJogoDosAnimais
            {
                Jogo = jogo,
                MilharHistorico = milharHistorico,
                CentenaHistorico = centenaHistorico
            };
        }

        private List<int> GerarMilhar(JogoDosAnimais jogo, IReadOnlyList<int> sorteio)
        {
            var tamanho = jogo.QuantidadeDezenasJogoMaximoNumerosEscolher;

            // Uma regra de deslocamento diferente para cada posição.
            var regras = Enumerable.Range(0, Deslocamentos.Length)
                                   .OrderBy(_ => _random.Next())
                                   .Take(tamanho)
                                   .ToList();

            var digitos = new List<int>(tamanho);

            for (var pos = 0; pos < tamanho && pos < sorteio.Count; pos++)
            {
                digitos.Add(AplicarRegra(jogo, sorteio[pos], regras[pos]));
            }

            return Completar(jogo, digitos);
        }

        /// <summary>
        /// Remove dígitos não permitidos e completa o jogo com dígitos aleatórios
        /// válidos. Retorna <c>null</c> quando não há dígitos suficientes
        /// (antes, esse cenário causava um loop infinito).
        /// </summary>
        private List<int> Completar(JogoDosAnimais jogo, List<int> digitos)
        {
            var tamanho = jogo.QuantidadeDezenasJogoMaximoNumerosEscolher;
            var restringir = jogo.NumerosUsarNoJogo.Count > 0;

            bool Permitido(int d) =>
                !jogo.NumerosIgnorarJogo.Contains(d) && (!restringir || jogo.NumerosUsarNoJogo.Contains(d));

            var resultado = digitos.Where(Permitido).Distinct().ToList();

            var faltantes = Enumerable.Range(jogo.RandNumeroAleatorioDe, jogo.RandNumeroAleatorioAte - jogo.RandNumeroAleatorioDe + 1)
                                      .Where(d => Permitido(d) && !resultado.Contains(d))
                                      .ToList();

            while (resultado.Count < tamanho && faltantes.Count > 0)
            {
                var indice = _random.Next(faltantes.Count);
                resultado.Add(faltantes[indice]);
                faltantes.RemoveAt(indice);
            }

            if (resultado.Count < tamanho)
            {
                return null;
            }

            resultado.Sort();
            return resultado;
        }

        /// <summary>Desloca o dígito e o mantém no intervalo de 0 a 9.</summary>
        public static int AplicarRegra(JogoDosAnimais jogo, int digito, int regra)
        {
            var numero = digito + Deslocamentos[Math.Clamp(regra, 0, Deslocamentos.Length - 1)];

            if (numero > jogo.DezenaMaximaPossivel)
            {
                return numero - 5;
            }

            return Math.Abs(numero);
        }
    }
}
