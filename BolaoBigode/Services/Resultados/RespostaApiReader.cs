using BolaoBigode.Domain.Loterias;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BolaoBigode.Services.Resultados
{
    /// <summary>Um concurso lido de uma API de resultados.</summary>
    /// <param name="Proximo">Próximo concurso, divulgado junto com o resultado (<c>null</c> se a fonte não informou).</param>
    public record ConcursoApi(ResultadoOficial Resultado, ProximoApi Proximo);

    /// <summary>Próximo concurso, como a fonte o divulga junto com um resultado.</summary>
    public record ProximoApi(int Numero, DateOnly? Data, decimal ValorEstimado, bool Acumulado);

    /// <summary>
    /// Converte as respostas JSON das APIs de resultados no formato do sistema.
    /// A API da Caixa e a loterias-api (que copia os dados da Caixa) usam os
    /// mesmos dados com nomes de campo diferentes.
    /// </summary>
    public static partial class RespostaApiReader
    {
        /// <summary>Resposta de servicebus2.caixa.gov.br/portaldeloterias/api/{modalidade}[/{numero}].</summary>
        /// <exception cref="FormatException">Resposta sem os dados esperados.</exception>
        public static ConcursoApi LerCaixa(Loteria loteria, JsonElement json)
        {
            var numero = Inteiro(json, "numero") ?? throw new FormatException($"Resposta da Caixa sem o número do concurso da {loteria.Nome}.");
            var crescentes = Dezenas(json, "listaDezenas").Concat(Dezenas(json, "listaDezenasSegundoSorteio")).ToList();

            var resultado = new ResultadoOficial(numero, Data(json, "dataApuracao"),
                Extracoes(loteria, numero, Dezenas(json, "dezenasSorteadasOrdemSorteio"), crescentes))
            {
                Rateio = Rateio(loteria, Itens(json, "listaRateioPremio")
                    .Select(f => new FaixaLida(Inteiro(f, "faixa"), Texto(f, "descricaoFaixa"), Inteiro(f, "numeroDeGanhadores"), Valor(f, "valorPremio"))))
            };

            return new ConcursoApi(resultado, Proximo(
                Inteiro(json, "numeroConcursoProximo"), Data(json, "dataProximoConcurso"),
                Valor(json, "valorEstimadoProximoConcurso"), Logico(json, "acumulado")));
        }

        /// <summary>Um concurso da loterias-api (loteriascaixa-api.herokuapp.com/api/{modalidade}[/{numero}]).</summary>
        /// <exception cref="FormatException">Resposta sem os dados esperados.</exception>
        public static ConcursoApi LerLoteriasApi(Loteria loteria, JsonElement json)
        {
            var numero = Inteiro(json, "concurso") ?? throw new FormatException($"Resposta da loterias-api sem o número do concurso da {loteria.Nome}.");

            var resultado = new ResultadoOficial(numero, Data(json, "data"),
                Extracoes(loteria, numero, Dezenas(json, "dezenasOrdemSorteio"), Dezenas(json, "dezenas")))
            {
                Rateio = Rateio(loteria, Itens(json, "premiacoes")
                    .Select(f => new FaixaLida(Inteiro(f, "faixa"), Texto(f, "descricao"), Inteiro(f, "ganhadores"), Valor(f, "valorPremio"))))
            };

            return new ConcursoApi(resultado, Proximo(
                Inteiro(json, "proximoConcurso"), Data(json, "dataProximoConcurso"),
                Valor(json, "valorEstimadoProximoConcurso"), Logico(json, "acumulou")));
        }

        /// <summary>
        /// Dezenas de cada sorteio, na ordem em que saíram quando a fonte a
        /// informa (senão em ordem crescente). Na Dupla Sena vêm as 12 juntas:
        /// as 6 primeiras são do 1º sorteio.
        /// </summary>
        /// <remarks>
        /// Com bolas a mais na ordem do sorteio, valem as primeiras: a Caixa
        /// publica 8 bolas no concurso 1307 da Timemania, cujo resultado
        /// divulgado são as 7 primeiras (11, 17, 26, 29, 32, 40 e 70).
        /// </remarks>
        private static IReadOnlyList<int[]> Extracoes(Loteria loteria, int numero, IReadOnlyList<int> naOrdem, IReadOnlyList<int> crescentes)
        {
            var porSorteio = loteria.DezenasSorteadas;
            var sorteios = loteria.SorteiosPorConcurso;
            var total = porSorteio * sorteios;
            var dezenas = naOrdem.Count == total ? naOrdem
                : crescentes.Count == total ? crescentes
                : sorteios == 1 && naOrdem.Count > total ? naOrdem.Take(total).ToList()
                : null;

            if (dezenas == null)
            {
                throw new FormatException(
                    $"O concurso {numero} da {loteria.Nome} veio com {Math.Max(naOrdem.Count, crescentes.Count)} dezenas; o esperado é {total}.");
            }

            var extracoes = Enumerable.Range(0, sorteios).Select(s => dezenas.Skip(s * porSorteio).Take(porSorteio).ToArray()).ToList();

            if (extracoes.Any(e => e.Distinct().Count() != porSorteio || e.Any(d => d < loteria.DezenaMinima || d > loteria.DezenaMaxima)))
            {
                throw new FormatException($"O concurso {numero} da {loteria.Nome} veio com dezenas repetidas ou fora do intervalo.");
            }

            return extracoes;
        }

        private record FaixaLida(int? Faixa, string Descricao, int? Ganhadores, decimal? Valor);

        /// <summary>
        /// Faixas em ordem. Na Dupla Sena, a faixa é do 2º sorteio quando os
        /// mesmos acertos já apareceram numa faixa anterior (a Caixa lista o
        /// 1º sorteio e depois o 2º).
        /// </summary>
        private static IReadOnlyList<RateioOficial> Rateio(Loteria loteria, IEnumerable<FaixaLida> faixas)
        {
            var lidas = faixas.ToList();
            var vistos = new HashSet<int>();
            var rateio = new List<RateioOficial>();

            for (var i = 0; i < lidas.Count; i++)
            {
                var faixa = lidas[i].Faixa is > 0 ? lidas[i].Faixa.Value : i + 1;
                var descricao = (lidas[i].Descricao ?? string.Empty).Trim();
                var acertos = Acertos(descricao);
                var sorteio = loteria.SorteiosPorConcurso > 1 && acertos.HasValue && !vistos.Add(acertos.Value) ? 2 : 1;

                rateio.Add(new RateioOficial(
                    faixa,
                    descricao.Length > 0 ? descricao : $"Faixa {faixa}",
                    acertos,
                    sorteio,
                    Math.Max(0, lidas[i].Ganhadores ?? 0),
                    Math.Round(Math.Max(0, lidas[i].Valor ?? 0), 2)));
            }

            return rateio.GroupBy(r => r.Faixa).Select(g => g.First()).OrderBy(r => r.Faixa).ToList();
        }

        /// <summary>"6 acertos" → 6; nomes antigos (Sena, Quina, Quadra, Terno) também; faixas especiais → <c>null</c>.</summary>
        private static int? Acertos(string descricao)
        {
            var m = RegexAcertos().Match(descricao);
            if (m.Success)
            {
                return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }

            return descricao.ToLowerInvariant() switch
            {
                "sena" => 6,
                "quina" => 5,
                "quadra" => 4,
                "terno" => 3,
                "duque" => 2,
                _ => null
            };
        }

        [GeneratedRegex(@"^(\d+)\s+acertos?$", RegexOptions.IgnoreCase)]
        private static partial Regex RegexAcertos();

        private static ProximoApi Proximo(int? numero, DateOnly? data, decimal? valorEstimado, bool? acumulado) =>
            numero is > 0 ? new ProximoApi(numero.Value, data, Math.Round(Math.Max(0, valorEstimado ?? 0), 2), acumulado ?? false) : null;

        private static IEnumerable<JsonElement> Itens(JsonElement json, string campo) =>
            json.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : Enumerable.Empty<JsonElement>();

        private static IReadOnlyList<int> Dezenas(JsonElement json, string campo) =>
            Itens(json, campo)
                .Select(d => d.ValueKind == JsonValueKind.Number ? d.GetInt32()
                    : int.TryParse(d.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : -1)
                .ToList();

        private static string Texto(JsonElement json, string campo) =>
            json.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static int? Inteiro(JsonElement json, string campo)
        {
            if (!json.TryGetProperty(campo, out var v))
            {
                return null;
            }

            return v.ValueKind switch
            {
                JsonValueKind.Number when v.TryGetInt32(out var n) => n,
                JsonValueKind.String when int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => n,
                _ => null
            };
        }

        /// <summary>Valores em reais; a fonte pode mandar 1.3E8.</summary>
        private static decimal? Valor(JsonElement json, string campo)
        {
            if (!json.TryGetProperty(campo, out var v))
            {
                return null;
            }

            return v.ValueKind switch
            {
                JsonValueKind.Number when v.TryGetDecimal(out var d) => d,
                JsonValueKind.Number => (decimal)v.GetDouble(),
                JsonValueKind.String when decimal.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
                _ => null
            };
        }

        private static bool? Logico(JsonElement json, string campo) =>
            json.TryGetProperty(campo, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

        /// <summary>"03/12/2026".</summary>
        private static DateOnly? Data(JsonElement json, string campo) =>
            DateOnly.TryParseExact(Texto(json, campo)?.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
                ? data
                : null;
    }
}
