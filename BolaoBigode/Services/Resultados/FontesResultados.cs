using BolaoBigode.Domain.Loterias;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BolaoBigode.Services.Resultados
{
    /// <summary>Uma API que publica os resultados das loterias da Caixa.</summary>
    public interface IFonteResultados
    {
        /// <summary>Nome exibido nos avisos e no log.</summary>
        string Nome { get; }

        /// <summary>
        /// Um concurso pelo número, ou o mais recente quando <paramref name="numero"/>
        /// é nulo. Devolve <c>null</c> quando o concurso ainda não foi sorteado.
        /// </summary>
        /// <exception cref="HttpRequestException">Fonte fora do ar ou com erro.</exception>
        /// <exception cref="FormatException">Resposta fora do formato esperado.</exception>
        Task<ConcursoApi> ObterAsync(Loteria loteria, int? numero, CancellationToken cancelamento);
    }

    /// <summary>
    /// API do Portal de Loterias da Caixa (a fonte oficial). Dá um concurso
    /// por vez; a consulta do último concurso pode vir de um cache atrasado,
    /// a de um número específico vem atualizada.
    /// </summary>
    public partial class CaixaResultadosClient : IFonteResultados
    {
        private readonly HttpClient _http;

        public CaixaResultadosClient(HttpClient http)
        {
            _http = http;
        }

        public string Nome => "API da Caixa";

        public async Task<ConcursoApi> ObterAsync(Loteria loteria, int? numero, CancellationToken cancelamento)
        {
            var endereco = numero.HasValue ? $"{loteria.CodigoApi}/{numero}" : loteria.CodigoApi;
            using var resposta = await _http.GetAsync(endereco, cancelamento);
            var corpo = await resposta.Content.ReadAsStringAsync(cancelamento);

            if (!resposta.IsSuccessStatusCode)
            {
                // Concurso ainda não sorteado: a Caixa responde 500 com o 404 do sistema interno na mensagem.
                if (numero.HasValue && (resposta.StatusCode == HttpStatusCode.NotFound || RegexNaoEncontrado().IsMatch(corpo)))
                {
                    return null;
                }

                throw new HttpRequestException($"{Nome} respondeu {(int)resposta.StatusCode} para {loteria.Nome}.", null, resposta.StatusCode);
            }

            using var json = Ler(corpo, Nome);
            return RespostaApiReader.LerCaixa(loteria, json.RootElement);
        }

        [GeneratedRegex(@"StatusCode\\?""\s*:\s*404")]
        private static partial Regex RegexNaoEncontrado();

        internal static JsonDocument Ler(string corpo, string fonte)
        {
            try
            {
                return JsonDocument.Parse(corpo);
            }
            catch (JsonException ex)
            {
                throw new FormatException($"{fonte} não devolveu JSON.", ex);
            }
        }
    }

    /// <summary>
    /// loterias-api (github.com/guto-alves/loterias-api), que copia os dados
    /// da Caixa. É a única que entrega todos os concursos numa só consulta:
    /// usada na carga completa e quando a Caixa está fora do ar.
    /// </summary>
    public class LoteriasApiClient : IFonteResultados
    {
        private readonly HttpClient _http;

        public LoteriasApiClient(HttpClient http)
        {
            _http = http;
        }

        public string Nome => "loterias-api";

        public async Task<ConcursoApi> ObterAsync(Loteria loteria, int? numero, CancellationToken cancelamento)
        {
            using var resposta = await _http.GetAsync($"{loteria.CodigoApi}/{(numero.HasValue ? numero.ToString() : "latest")}", cancelamento);

            if (numero.HasValue && resposta.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            using var json = await LerAsync(resposta, loteria, cancelamento);
            return RespostaApiReader.LerLoteriasApi(loteria, json.RootElement);
        }

        /// <summary>Todos os concursos da modalidade (alguns podem faltar: quem chama confere as lacunas).</summary>
        public async Task<IReadOnlyList<ConcursoApi>> ListarTodosAsync(Loteria loteria, CancellationToken cancelamento)
        {
            using var resposta = await _http.GetAsync(loteria.CodigoApi, HttpCompletionOption.ResponseHeadersRead, cancelamento);
            using var json = await LerAsync(resposta, loteria, cancelamento);

            if (json.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException($"{Nome} não devolveu a lista de concursos da {loteria.Nome}.");
            }

            return json.RootElement.EnumerateArray().Select(c => RespostaApiReader.LerLoteriasApi(loteria, c)).ToList();
        }

        private async Task<JsonDocument> LerAsync(HttpResponseMessage resposta, Loteria loteria, CancellationToken cancelamento)
        {
            if (!resposta.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"{Nome} respondeu {(int)resposta.StatusCode} para {loteria.Nome}.", null, resposta.StatusCode);
            }

            await using var fluxo = await resposta.Content.ReadAsStreamAsync(cancelamento);
            try
            {
                return await JsonDocument.ParseAsync(fluxo, default, cancelamento);
            }
            catch (JsonException ex)
            {
                throw new FormatException($"{Nome} não devolveu JSON.", ex);
            }
        }
    }

    /// <summary>Seção <c>ResultadosApi</c> do appsettings.</summary>
    public class ResultadosApiOptions
    {
        public const string Secao = "ResultadosApi";

        /// <summary>Liga a atualização automática (desligada nos testes).</summary>
        public bool Habilitada { get; set; } = true;

        /// <summary>Intervalo entre as consultas automáticas.</summary>
        public int IntervaloMinutos { get; set; } = 30;

        public string UrlCaixa { get; set; } = "https://servicebus2.caixa.gov.br/portaldeloterias/api/";

        public string UrlLoteriasApi { get; set; } = "https://loteriascaixa-api.herokuapp.com/api/";
    }
}
