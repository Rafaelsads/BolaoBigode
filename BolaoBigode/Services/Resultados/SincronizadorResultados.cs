using BolaoBigode.Data;
using BolaoBigode.Domain.Loterias;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace BolaoBigode.Services.Resultados
{
    /// <summary>Resultado da atualização de uma modalidade.</summary>
    /// <param name="Novos">Concursos incluídos no histórico.</param>
    /// <param name="Ultimo">Último concurso no histórico depois da atualização.</param>
    /// <param name="CargaCompleta">O histórico foi substituído pelo oficial completo.</param>
    /// <param name="Erro">Motivo da falha (<c>null</c> quando deu certo).</param>
    public record ResultadoSincronizacao(Loteria Loteria, int Novos, int Ultimo, bool CargaCompleta, string Erro)
    {
        public bool Sucesso => Erro == null;
    }

    /// <summary>Última atualização feita (automática ou pelo administrador), para a tela do histórico.</summary>
    public class SituacaoSincronizacao
    {
        private readonly object _trava = new();
        private (DateTime Quando, IReadOnlyList<ResultadoSincronizacao> Resultados)? _ultima;

        /// <summary>Quando foi a última atualização (UTC) e o que aconteceu em cada modalidade.</summary>
        public (DateTime Quando, IReadOnlyList<ResultadoSincronizacao> Resultados)? Ultima
        {
            get { lock (_trava) { return _ultima; } }
        }

        /// <summary>Guarda o resultado; modalidades fora desta atualização mantêm o anterior.</summary>
        public void Registrar(DateTime quando, IReadOnlyList<ResultadoSincronizacao> resultados)
        {
            lock (_trava)
            {
                var atualizadas = resultados.Select(r => r.Loteria.Tipo).ToHashSet();
                var anteriores = _ultima?.Resultados.Where(r => !atualizadas.Contains(r.Loteria.Tipo)) ?? Enumerable.Empty<ResultadoSincronizacao>();
                _ultima = (quando, resultados.Concat(anteriores).ToList());
            }
        }
    }

    /// <summary>
    /// Mantém o histórico das modalidades com API igual ao oficial. Se o
    /// histórico ainda não é o oficial completo (veio dos arquivos ou foi
    /// digitado) ou não tem o rateio, baixa todos os concursos e o substitui;
    /// depois só busca os concursos novos. Também grava o próximo concurso de cada modalidade.
    /// Usa a API da Caixa e, quando ela falha, a loterias-api.
    /// </summary>
    public class SincronizadorResultados
    {
        /// <summary>Uma atualização por vez (a automática e a do administrador usam a mesma trava).</summary>
        private static readonly SemaphoreSlim Trava = new(1, 1);

        /// <summary>Limite de concursos novos por atualização (proteção contra laço sem fim).</summary>
        private const int MaximoNovos = 200;

        /// <summary>Atrasado mais que isso, é mais rápido baixar tudo de uma vez do que um concurso por consulta.</summary>
        private const int AtrasoParaCargaCompleta = 30;

        private readonly IHistoricoSorteiosAdmin _historico;
        private readonly CaixaResultadosClient _caixa;
        private readonly LoteriasApiClient _loteriasApi;
        private readonly SituacaoSincronizacao _situacao;
        private readonly TimeProvider _relogio;
        private readonly ILogger<SincronizadorResultados> _logger;

        /// <summary>A Caixa falhou nesta atualização: as próximas consultas vão direto para a loterias-api.</summary>
        private bool _caixaFora;

        public SincronizadorResultados(
            IHistoricoSorteiosAdmin historico,
            CaixaResultadosClient caixa,
            LoteriasApiClient loteriasApi,
            SituacaoSincronizacao situacao,
            TimeProvider relogio,
            ILogger<SincronizadorResultados> logger)
        {
            _historico = historico;
            _caixa = caixa;
            _loteriasApi = loteriasApi;
            _situacao = situacao;
            _relogio = relogio;
            _logger = logger;
        }

        /// <summary>
        /// Atualiza as modalidades que a Caixa publica (todas, ou só as de
        /// <paramref name="somente"/>). Devolve <c>null</c> se outra atualização
        /// já está em andamento.
        /// </summary>
        public async Task<IReadOnlyList<ResultadoSincronizacao>> SincronizarAsync(CancellationToken cancelamento, IReadOnlyCollection<TipoConcurso> somente = null)
        {
            if (!await Trava.WaitAsync(0, cancelamento))
            {
                return null;
            }

            try
            {
                _caixaFora = false;
                var resultados = new List<ResultadoSincronizacao>();

                foreach (var loteria in CatalogoLoterias.Todas.Where(l => l.TemApi && (somente == null || somente.Contains(l.Tipo))))
                {
                    resultados.Add(await SincronizarAsync(loteria, cancelamento));
                }

                _situacao.Registrar(_relogio.GetUtcNow().UtcDateTime, resultados);
                return resultados;
            }
            finally
            {
                Trava.Release();
            }
        }

        private async Task<ResultadoSincronizacao> SincronizarAsync(Loteria loteria, CancellationToken cancelamento)
        {
            try
            {
                // Histórico importado antes das APIs pode ser oficial mas sem o rateio:
                // a carga completa (uma vez) traz o rateio de todos os concursos.
                var situacao = _historico.Situacao(loteria.Tipo);
                var completo = situacao.Oficial && _historico.ContarComRateio(loteria.Tipo) * 2 >= situacao.Concursos;
                var resultado = completo
                    ? await AtualizarAsync(loteria, situacao, cancelamento)
                    : await CarregarTudoAsync(loteria, cancelamento);

                if (resultado.Novos > 0 || resultado.CargaCompleta)
                {
                    _logger.LogInformation(
                        "{Loteria}: {Novos} concurso(s) novo(s), último {Ultimo}{Carga}.",
                        loteria.Nome, resultado.Novos, resultado.Ultimo, resultado.CargaCompleta ? " (histórico oficial completo)" : string.Empty);
                }

                return resultado;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancelamento.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Não foi possível atualizar os resultados da {Loteria}.", loteria.Nome);
                return new ResultadoSincronizacao(loteria, 0, 0, false, Mensagem(ex));
            }
        }

        /// <summary>Histórico já oficial: inclui os concursos novos e renova o rateio do último.</summary>
        private async Task<ResultadoSincronizacao> AtualizarAsync(Loteria loteria, SituacaoHistorico situacao, CancellationToken cancelamento)
        {
            var concursos = new Dictionary<int, ConcursoApi>();

            // O "último concurso" da Caixa pode vir de um cache atrasado: depois
            // dele, os números seguintes são consultados um a um até não haver mais.
            var recente = await ObterAsync(loteria, null, cancelamento);
            if (recente != null)
            {
                if (recente.Resultado.Concurso - situacao.Ultimo > AtrasoParaCargaCompleta)
                {
                    return await CarregarTudoAsync(loteria, cancelamento);
                }

                concursos[recente.Resultado.Concurso] = recente;
            }

            var conhecido = Math.Max(situacao.Ultimo, recente?.Resultado.Concurso ?? 0);
            for (var numero = situacao.Ultimo + 1; numero <= situacao.Ultimo + MaximoNovos; numero++)
            {
                if (concursos.ContainsKey(numero))
                {
                    continue;
                }

                var concurso = await ObterAsync(loteria, numero, cancelamento);
                if (concurso != null)
                {
                    concursos[numero] = concurso;
                }
                else if (numero > conhecido)
                {
                    break;
                }
            }

            // O rateio sai algumas horas depois do sorteio: renova o do último concurso.
            if (situacao.Ultimo > 0 && !concursos.ContainsKey(situacao.Ultimo))
            {
                var ultimo = await ObterAsync(loteria, situacao.Ultimo, cancelamento);
                if (ultimo != null)
                {
                    concursos[situacao.Ultimo] = ultimo;
                }
            }

            if (concursos.Count == 0)
            {
                return new ResultadoSincronizacao(loteria, 0, situacao.Ultimo, false, null);
            }

            var resumo = _historico.Importar(loteria.Tipo, concursos.Values.Select(c => c.Resultado).ToList(), substituirDivergentes: true);
            GravarProximo(loteria, concursos.Values, Math.Max(situacao.Ultimo, resumo.Ultimo));

            return new ResultadoSincronizacao(loteria, concursos.Keys.Count(n => n > situacao.Ultimo), Math.Max(situacao.Ultimo, resumo.Ultimo), false, null);
        }

        /// <summary>
        /// Baixa todos os concursos (loterias-api), completa os que faltarem e os
        /// novos pela Caixa e substitui o histórico da modalidade pelo oficial.
        /// </summary>
        private async Task<ResultadoSincronizacao> CarregarTudoAsync(Loteria loteria, CancellationToken cancelamento)
        {
            var concursos = new Dictionary<int, ConcursoApi>();

            foreach (var concurso in await _loteriasApi.ListarTodosAsync(loteria, cancelamento))
            {
                concursos.TryAdd(concurso.Resultado.Concurso, concurso);
            }

            if (concursos.Count == 0)
            {
                throw new InvalidOperationException($"A {_loteriasApi.Nome} não devolveu concursos da {loteria.Nome}.");
            }

            // Concursos mais novos que a lista (ela é atualizada algumas horas depois do sorteio).
            var maior = concursos.Keys.Max();
            for (var numero = maior + 1; numero <= maior + MaximoNovos; numero++)
            {
                var novo = await ObterAsync(loteria, numero, cancelamento);
                if (novo == null)
                {
                    break;
                }

                concursos[numero] = novo;
            }

            var lacunas = Enumerable.Range(1, concursos.Keys.Max()).Where(n => !concursos.ContainsKey(n)).ToList();
            foreach (var numero in lacunas)
            {
                var concurso = await ObterAsync(loteria, numero, cancelamento);
                if (concurso != null)
                {
                    concursos[numero] = concurso;
                }
            }

            var faltando = lacunas.Where(n => !concursos.ContainsKey(n)).ToList();
            if (faltando.Count > 0)
            {
                throw new InvalidOperationException(
                    $"As APIs não têm {faltando.Count} concurso(s) da {loteria.Nome} (ex.: {string.Join(", ", faltando.Take(5))}); o histórico atual foi mantido.");
            }

            var resumo = _historico.Importar(loteria.Tipo, concursos.Values.Select(c => c.Resultado).ToList());
            GravarProximo(loteria, concursos.Values, resumo.Ultimo);

            return new ResultadoSincronizacao(loteria, resumo.Substituiu ? concursos.Count : 0, resumo.Ultimo, resumo.Substituiu, null);
        }

        /// <summary>Grava o próximo concurso divulgado junto com o último resultado.</summary>
        private void GravarProximo(Loteria loteria, IEnumerable<ConcursoApi> concursos, int ultimoNoHistorico)
        {
            var maisRecente = concursos.OrderByDescending(c => c.Resultado.Concurso).First();
            var proximo = maisRecente.Proximo;

            if (proximo == null || maisRecente.Resultado.Concurso < ultimoNoHistorico || proximo.Numero <= maisRecente.Resultado.Concurso)
            {
                return;
            }

            _historico.GravarProximo(new ProximoConcurso(
                loteria.Tipo, proximo.Numero, proximo.Data, proximo.ValorEstimado, proximo.Acumulado,
                maisRecente.Resultado.Concurso, _relogio.GetUtcNow().UtcDateTime));
        }

        /// <summary>
        /// Consulta a Caixa; se ela estiver fora do ar, a loterias-api. Um
        /// concurso com dados fora das regras também é buscado na loterias-api,
        /// mas a Caixa continua sendo consultada para os demais.
        /// </summary>
        private async Task<ConcursoApi> ObterAsync(Loteria loteria, int? numero, CancellationToken cancelamento)
        {
            if (!_caixaFora)
            {
                try
                {
                    return await _caixa.ObterAsync(loteria, numero, cancelamento);
                }
                catch (FormatException ex)
                {
                    _logger.LogWarning("{Fonte}: {Erro} Tentando a {Outra}.", _caixa.Nome, ex.Message, _loteriasApi.Nome);
                }
                catch (Exception ex) when (Falha(ex, cancelamento))
                {
                    _caixaFora = true;
                    _logger.LogWarning("{Fonte} indisponível ({Erro}); usando a {Outra}.", _caixa.Nome, Mensagem(ex), _loteriasApi.Nome);
                }
            }

            return await _loteriasApi.ObterAsync(loteria, numero, cancelamento);
        }

        /// <summary>Falha da fonte (rede, tempo esgotado, resposta inválida), não um cancelamento pedido.</summary>
        private static bool Falha(Exception ex, CancellationToken cancelamento) =>
            ex is HttpRequestException or FormatException
            || (ex is OperationCanceledException && !cancelamento.IsCancellationRequested);

        private static string Mensagem(Exception ex) => ex switch
        {
            OperationCanceledException => "a consulta demorou demais",
            HttpRequestException or FormatException or InvalidOperationException => ex.Message,
            _ => "erro inesperado ao gravar os resultados (detalhes no log)"
        };
    }

    /// <summary>Atualiza os resultados ao iniciar e depois a cada intervalo configurado.</summary>
    public class SincronizacaoResultadosService : BackgroundService
    {
        private readonly IServiceScopeFactory _escopos;
        private readonly ResultadosApiOptions _opcoes;
        private readonly ILogger<SincronizacaoResultadosService> _logger;

        public SincronizacaoResultadosService(
            IServiceScopeFactory escopos,
            IOptions<ResultadosApiOptions> opcoes,
            ILogger<SincronizacaoResultadosService> logger)
        {
            _escopos = escopos;
            _opcoes = opcoes.Value;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken parada)
        {
            if (!_opcoes.Habilitada)
            {
                return;
            }

            await Task.Yield();
            using var intervalo = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(5, _opcoes.IntervaloMinutos)));

            do
            {
                try
                {
                    using var escopo = _escopos.CreateScope();
                    await escopo.ServiceProvider.GetRequiredService<SincronizadorResultados>().SincronizarAsync(parada);
                }
                catch (Exception ex) when (!parada.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Falha na atualização automática dos resultados.");
                }
            }
            while (await intervalo.WaitForNextTickAsync(parada));
        }
    }
}
