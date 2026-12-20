using BolaoVille.Domain.Bolao;
using BolaoVille.Domain.Jogos;
using BolaoVille.Domain.Loterias;
using BolaoVille.Services.Resultados;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoVille.Data
{
    /// <summary>Manutenção do histórico pelo administrador.</summary>
    public interface IHistoricoSorteiosAdmin
    {
        int Contar(TipoConcurso tipo);

        /// <summary>Sorteios mais recentes (todas as extrações), do mais novo para o mais antigo.</summary>
        IReadOnlyList<SorteioHistorico> ListarRecentes(TipoConcurso tipo, int quantidade);

        /// <summary>
        /// Inclui o resultado de um novo concurso no fim do histórico. Para a
        /// Dupla Sena, <paramref name="extracoes"/> tem os dois sorteios.
        /// </summary>
        /// <returns>A sequência atribuída ao concurso.</returns>
        int Adicionar(TipoConcurso tipo, IReadOnlyList<int[]> extracoes, int? numeroConcurso, DateOnly? data);

        /// <summary>Remove o concurso mais recente e o rateio dele (para corrigir um lançamento errado).</summary>
        bool RemoverUltimo(TipoConcurso tipo);

        /// <summary>
        /// Indica se o resultado já está no histórico: mesmo número de concurso
        /// ou mesmas dezenas entre os sorteios mais recentes.
        /// </summary>
        bool Contem(TipoConcurso tipo, int? numeroConcurso, int[] dezenas);

        /// <summary>
        /// Importa resultados oficiais. Arquivo completo (do concurso 1 ao último,
        /// sem lacunas) substitui o histórico da loteria; parcial atualiza e acrescenta.
        /// </summary>
        /// <param name="substituirDivergentes">
        /// Concurso já no histórico com outras dezenas: <c>true</c> fica o resultado
        /// importado (a API é a fonte oficial); <c>false</c> recusa a importação.
        /// </param>
        /// <exception cref="InvalidOperationException">Concurso existente com dezenas diferentes (arquivo parcial).</exception>
        ResumoImportacaoResultados Importar(TipoConcurso tipo, IReadOnlyList<ResultadoOficial> resultados, bool substituirDivergentes = false);

        /// <summary>Quantos concursos há no histórico e se ele é o oficial completo.</summary>
        SituacaoHistorico Situacao(TipoConcurso tipo);

        /// <summary>Quantos concursos têm o rateio da Caixa gravado.</summary>
        int ContarComRateio(TipoConcurso tipo);

        /// <summary>Grava (ou substitui) o próximo concurso da modalidade.</summary>
        void GravarProximo(ProximoConcurso proximo);
    }

    /// <param name="Concursos">Concursos distintos no histórico.</param>
    /// <param name="Ultimo">Maior posição (= nº do último concurso quando o histórico é oficial).</param>
    /// <param name="Oficial">Todos os concursos de 1 a <paramref name="Ultimo"/>, cada um com o número oficial.</param>
    public record SituacaoHistorico(int Concursos, int Ultimo, bool Oficial);

    /// <summary>Consulta pública dos resultados oficiais.</summary>
    public interface IResultadosOficiais
    {
        PaginaResultados Listar(TipoConcurso tipo, int pagina, int tamanhoPagina);

        /// <summary>Resultado de um concurso; <c>null</c> quando não está no histórico.</summary>
        ConcursoOficial ObterConcurso(TipoConcurso tipo, int numero);

        /// <summary>
        /// Resultados de vários concursos numa só consulta, pelo número. Os que
        /// não estão no histórico ficam fora do dicionário.
        /// </summary>
        IReadOnlyDictionary<int, ConcursoOficial> ObterConcursos(TipoConcurso tipo, IReadOnlyCollection<int> numeros);

        /// <summary>Próximo concurso de cada modalidade que a Caixa publica (os "jogos em aberto").</summary>
        IReadOnlyList<ProximoConcurso> ListarProximos();
    }

    public static class ResultadosOficiaisDosConcursos
    {
        /// <summary>
        /// Resultado oficial de um concurso do bolão, pelo nº da Caixa; <c>null</c>
        /// quando o concurso não tem o nº ou ele não está no histórico.
        /// </summary>
        public static ConcursoOficial ObterDoConcurso(this IResultadosOficiais resultados, Concurso concurso)
        {
            ArgumentNullException.ThrowIfNull(resultados);

            return concurso?.NumeroConcurso is int numero ? resultados.ObterConcurso(concurso.Loteria, numero) : null;
        }

        /// <summary>
        /// Resultado oficial de cada concurso do bolão que tem o nº da Caixa, numa
        /// consulta por modalidade, pelo identificador do concurso. Os que não estão
        /// no histórico ficam fora do dicionário.
        /// </summary>
        public static IReadOnlyDictionary<string, ConcursoOficial> ObterDosConcursos(this IResultadosOficiais resultados,
            IEnumerable<Concurso> concursos)
        {
            ArgumentNullException.ThrowIfNull(resultados);
            ArgumentNullException.ThrowIfNull(concursos);

            var oficiais = new Dictionary<string, ConcursoOficial>();

            foreach (var modalidade in concursos.Where(c => c.NumeroConcurso.HasValue).GroupBy(c => c.Loteria))
            {
                var porNumero = resultados.ObterConcursos(modalidade.Key,
                    modalidade.Select(c => c.NumeroConcurso.Value).Distinct().ToList());

                foreach (var concurso in modalidade)
                {
                    if (porNumero.TryGetValue(concurso.NumeroConcurso.Value, out var oficial))
                    {
                        oficiais[concurso.Id] = oficial;
                    }
                }
            }

            return oficiais;
        }
    }

    /// <summary>
    /// Histórico de sorteios no PostgreSQL (tabela <c>sorteios</c>). As leituras
    /// usadas pela geração ficam em cache e são descartadas a cada alteração.
    /// </summary>
    public class HistoricoSorteiosRepository : IHistoricoSorteiosRepository, IHistoricoSorteiosAdmin, IResultadosOficiais
    {
        private const string ChaveCombinacoes = "historico:combinacoes";
        private static readonly TimeSpan DuracaoCache = TimeSpan.FromHours(6);

        private readonly BolaoDbContext _db;
        private readonly IMemoryCache _cache;

        public HistoricoSorteiosRepository(BolaoDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public IReadOnlyList<string> ObterLinhas(TipoConcurso tipo) =>
            _cache.GetOrCreate(ChaveLinhas(tipo), entrada =>
            {
                entrada.AbsoluteExpirationRelativeToNow = DuracaoCache;

                // Mais recente primeiro; na Dupla Sena, 1ª extração antes da 2ª.
                return (IReadOnlyList<string>)_db.Sorteios
                    .AsNoTracking()
                    .Where(s => s.Loteria == tipo)
                    .OrderByDescending(s => s.Sequencia)
                    .ThenBy(s => s.Extracao)
                    .Select(s => s.Dezenas)
                    .AsEnumerable()
                    .Select(d => string.Join(",", d))
                    .ToList();
            });

        public IReadOnlySet<string> ObterCombinacoesHistoricas() =>
            _cache.GetOrCreate(ChaveCombinacoes, entrada =>
            {
                entrada.AbsoluteExpirationRelativeToNow = DuracaoCache;

                var combinacoes = new HashSet<string>(StringComparer.Ordinal);
                foreach (var dezenas in _db.Sorteios.AsNoTracking().Select(s => s.Dezenas).AsEnumerable())
                {
                    combinacoes.Add(CombinacaoHelper.ObterChave(dezenas));
                }

                return (IReadOnlySet<string>)combinacoes;
            });

        public int Contar(TipoConcurso tipo) =>
            _db.Sorteios.Where(s => s.Loteria == tipo).Select(s => s.Sequencia).Distinct().Count();

        public IReadOnlyList<SorteioHistorico> ListarRecentes(TipoConcurso tipo, int quantidade)
        {
            var ultimaSequencia = _db.Sorteios.Where(s => s.Loteria == tipo).Max(s => (int?)s.Sequencia) ?? 0;
            var limite = ultimaSequencia - quantidade;

            return _db.Sorteios
                .AsNoTracking()
                .Where(s => s.Loteria == tipo && s.Sequencia > limite)
                .OrderByDescending(s => s.Sequencia)
                .ThenBy(s => s.Extracao)
                .AsEnumerable()
                .Select(s => new SorteioHistorico(s.Sequencia, s.Extracao, s.Dezenas, s.NumeroConcurso, s.Data))
                .ToList();
        }

        public int Adicionar(TipoConcurso tipo, IReadOnlyList<int[]> extracoes, int? numeroConcurso, DateOnly? data)
        {
            if (extracoes == null || extracoes.Count is < 1 or > 2)
            {
                throw new ArgumentException("Informe uma ou duas extrações.", nameof(extracoes));
            }

            // O histórico segue a numeração dos concursos da Caixa (sequência = nº do concurso).
            var sequencia = numeroConcurso ?? (_db.Sorteios.Where(s => s.Loteria == tipo).Max(s => (int?)s.Sequencia) ?? 0) + 1;

            if (_db.Sorteios.Any(s => s.Loteria == tipo && s.Sequencia == sequencia))
            {
                throw new InvalidOperationException($"O concurso {sequencia} já está no histórico.");
            }

            var agora = DateTime.UtcNow;

            for (var i = 0; i < extracoes.Count; i++)
            {
                _db.Sorteios.Add(new SorteioEntidade
                {
                    Loteria = tipo,
                    Sequencia = sequencia,
                    Extracao = (short)(i + 1),
                    Dezenas = extracoes[i],
                    NumeroConcurso = numeroConcurso ?? sequencia,
                    Data = data,
                    CriadoEm = agora
                });
            }

            _db.SaveChanges();
            LimparCache(tipo);
            return sequencia;
        }

        public bool RemoverUltimo(TipoConcurso tipo)
        {
            var ultima = _db.Sorteios.Where(s => s.Loteria == tipo).Max(s => (int?)s.Sequencia);

            if (ultima == null)
            {
                return false;
            }

            var numeros = _db.Sorteios
                .Where(s => s.Loteria == tipo && s.Sequencia == ultima)
                .Select(s => s.NumeroConcurso ?? s.Sequencia)
                .Distinct()
                .ToList();

            _db.Sorteios.Where(s => s.Loteria == tipo && s.Sequencia == ultima).ExecuteDelete();

            // O rateio do concurso removido não pode ficar valendo para um resultado
            // digitado de novo (a conferência mostraria os prêmios antigos).
            _db.Rateios.Where(r => r.Loteria == tipo && numeros.Contains(r.NumeroConcurso)).ExecuteDelete();

            LimparCache(tipo);
            return true;
        }

        public bool Contem(TipoConcurso tipo, int? numeroConcurso, int[] dezenas)
        {
            const int Recentes = 10;

            if (numeroConcurso.HasValue && _db.Sorteios.Any(s => s.Loteria == tipo && s.NumeroConcurso == numeroConcurso))
            {
                return true;
            }

            if (dezenas == null || dezenas.Length == 0)
            {
                return false;
            }

            var ultima = _db.Sorteios.Where(s => s.Loteria == tipo).Max(s => (int?)s.Sequencia) ?? 0;

            return _db.Sorteios
                .AsNoTracking()
                .Where(s => s.Loteria == tipo && s.Sequencia > ultima - Recentes)
                .Select(s => s.Dezenas)
                .AsEnumerable()
                .Any(d => d.SequenceEqual(dezenas));
        }

        public ResumoImportacaoResultados Importar(TipoConcurso tipo, IReadOnlyList<ResultadoOficial> resultados, bool substituirDivergentes = false)
        {
            ArgumentNullException.ThrowIfNull(resultados);

            var porConcurso = resultados.GroupBy(r => r.Concurso).ToDictionary(g => g.Key, g => g.First());
            var ultimo = porConcurso.Keys.Max();
            var completo = porConcurso.Count == ultimo && porConcurso.ContainsKey(1);
            var agora = DateTime.UtcNow;
            var existentes = _db.Sorteios.Where(s => s.Loteria == tipo).ToList();
            int inseridos = 0, atualizados = 0, removidos = 0;

            if (completo)
            {
                // Fonte oficial completa: substitui o histórico da loteria
                // (remoção e inclusão gravadas juntas, numa única transação).
                removidos = existentes.Count;
                _db.Sorteios.RemoveRange(existentes);

                foreach (var r in porConcurso.Values.OrderBy(r => r.Concurso))
                {
                    for (var e = 0; e < r.Extracoes.Count; e++)
                    {
                        _db.Sorteios.Add(Novo(tipo, r, e, agora));
                        inseridos++;
                    }
                }
            }
            else
            {
                var indice = existentes.ToDictionary(s => (s.Sequencia, (int)s.Extracao));
                var divergentes = new List<int>();

                foreach (var r in porConcurso.Values)
                {
                    for (var e = 0; e < r.Extracoes.Count; e++)
                    {
                        if (!indice.TryGetValue((r.Concurso, e + 1), out var atual))
                        {
                            _db.Sorteios.Add(Novo(tipo, r, e, agora));
                            inseridos++;
                            continue;
                        }

                        if (!substituirDivergentes && !atual.Dezenas.OrderBy(d => d).SequenceEqual(r.Extracoes[e].OrderBy(d => d)))
                        {
                            divergentes.Add(r.Concurso);
                            continue;
                        }

                        atual.Dezenas = r.Extracoes[e];
                        atual.NumeroConcurso = r.Concurso;
                        atual.Data = r.Data ?? atual.Data;
                        atualizados++;
                    }
                }

                if (divergentes.Count > 0)
                {
                    // Nada desta importação pode ficar pendente no contexto.
                    _db.ChangeTracker.Clear();
                    throw new InvalidOperationException(
                        $"{divergentes.Count} concurso(s) já estão no histórico com dezenas diferentes (ex.: {string.Join(", ", divergentes.Take(5))}). " +
                        "Importe o arquivo completo (do concurso 1 em diante) para substituir o histórico.");
                }
            }

            GravarRateios(tipo, porConcurso.Values.Where(r => r.Rateio.Count > 0).ToList());

            try
            {
                _db.SaveChanges();
            }
            finally
            {
                // Milhares de linhas: não ficam no contexto (nem pendentes, se a gravação falhar).
                _db.ChangeTracker.Clear();
            }

            LimparCache(tipo);

            return new ResumoImportacaoResultados(inseridos, atualizados, removidos, ultimo, completo);
        }

        /// <summary>
        /// Substitui o rateio dos concursos informados (os demais ficam como
        /// estão). Atualiza no lugar em vez de remover e incluir a mesma chave.
        /// Gravado junto com os sorteios, no SaveChanges de quem chama.
        /// </summary>
        private void GravarRateios(TipoConcurso tipo, IReadOnlyList<ResultadoOficial> resultados)
        {
            if (resultados.Count == 0)
            {
                return;
            }

            var numeros = resultados.Select(r => r.Concurso).ToList();
            var existentes = _db.Rateios
                .Where(r => r.Loteria == tipo && numeros.Contains(r.NumeroConcurso))
                .ToDictionary(r => (r.NumeroConcurso, r.Faixa));

            foreach (var resultado in resultados)
            {
                foreach (var faixa in resultado.Rateio.GroupBy(f => f.Faixa).Select(g => g.First()))
                {
                    if (!existentes.Remove((resultado.Concurso, faixa.Faixa), out var entidade))
                    {
                        entidade = new RateioEntidade { Loteria = tipo, NumeroConcurso = resultado.Concurso, Faixa = faixa.Faixa };
                        _db.Rateios.Add(entidade);
                    }

                    entidade.Descricao = faixa.Descricao.Length > 60 ? faixa.Descricao[..60] : faixa.Descricao;
                    entidade.Acertos = faixa.Acertos;
                    entidade.Sorteio = (short)faixa.Sorteio;
                    entidade.Ganhadores = faixa.Ganhadores;
                    entidade.ValorPremio = faixa.ValorPremio;
                }
            }

            // Faixas que a fonte deixou de publicar para esses concursos.
            _db.Rateios.RemoveRange(existentes.Values);
        }

        private static SorteioEntidade Novo(TipoConcurso tipo, ResultadoOficial r, int extracao, DateTime agora) => new()
        {
            Loteria = tipo,
            Sequencia = r.Concurso,
            Extracao = (short)(extracao + 1),
            Dezenas = r.Extracoes[extracao],
            NumeroConcurso = r.Concurso,
            Data = r.Data,
            CriadoEm = agora
        };

        public PaginaResultados Listar(TipoConcurso tipo, int pagina, int tamanhoPagina)
        {
            tamanhoPagina = Math.Clamp(tamanhoPagina, 1, 200);
            var total = _db.Sorteios.Where(s => s.Loteria == tipo).Select(s => s.Sequencia).Distinct().Count();
            pagina = Math.Clamp(pagina, 1, Math.Max(1, (int)Math.Ceiling(total / (double)tamanhoPagina)));

            var sequencias = _db.Sorteios.Where(s => s.Loteria == tipo)
                .Select(s => s.Sequencia).Distinct()
                .OrderByDescending(s => s)
                .Skip((pagina - 1) * tamanhoPagina).Take(tamanhoPagina)
                .ToList();

            var linhas = _db.Sorteios.AsNoTracking()
                .Where(s => s.Loteria == tipo && sequencias.Contains(s.Sequencia))
                .OrderByDescending(s => s.Sequencia).ThenBy(s => s.Extracao)
                .ToList();

            return new PaginaResultados(Agrupar(linhas), total, pagina, tamanhoPagina);
        }

        public ConcursoOficial ObterConcurso(TipoConcurso tipo, int numero) =>
            ObterConcursos(tipo, new[] { numero }).GetValueOrDefault(numero);

        public IReadOnlyDictionary<int, ConcursoOficial> ObterConcursos(TipoConcurso tipo, IReadOnlyCollection<int> numeros)
        {
            var procurados = (numeros ?? Array.Empty<int>()).Distinct().ToList();

            if (procurados.Count == 0)
            {
                return new Dictionary<int, ConcursoOficial>();
            }

            // Sorteios sem número de concurso (histórico antigo) são achados pela sequência.
            var linhas = _db.Sorteios.AsNoTracking()
                .Where(s => s.Loteria == tipo
                    && ((s.NumeroConcurso != null && procurados.Contains(s.NumeroConcurso.Value))
                        || (s.NumeroConcurso == null && procurados.Contains(s.Sequencia))))
                .ToList();

            var rateios = _db.Rateios.AsNoTracking()
                .Where(r => r.Loteria == tipo && procurados.Contains(r.NumeroConcurso))
                .OrderBy(r => r.Faixa)
                .ToList()
                .ToLookup(r => r.NumeroConcurso);

            // Se o mesmo número aparecer das duas formas, vale o sorteio numerado.
            return Agrupar(linhas.Where(s => s.NumeroConcurso != null))
                .Concat(Agrupar(linhas.Where(s => s.NumeroConcurso == null)))
                .GroupBy(c => c.Numero)
                .ToDictionary(g => g.Key, g => g.First() with { Rateio = rateios[g.Key].Select(ParaDominio).ToList() });
        }

        public IReadOnlyList<ProximoConcurso> ListarProximos() =>
            _db.ProximosConcursos.AsNoTracking()
                .ToList()
                .Select(p => new ProximoConcurso(p.Loteria, p.Numero, p.Data, p.ValorEstimado, p.Acumulado, p.UltimoConcurso, p.AtualizadoEm))
                .ToList();

        public void GravarProximo(ProximoConcurso proximo)
        {
            ArgumentNullException.ThrowIfNull(proximo);

            var entidade = _db.ProximosConcursos.Find(proximo.Loteria);
            if (entidade == null)
            {
                entidade = new ProximoConcursoEntidade { Loteria = proximo.Loteria };
                _db.ProximosConcursos.Add(entidade);
            }

            entidade.Numero = proximo.Numero;
            entidade.Data = proximo.Data;
            entidade.ValorEstimado = proximo.ValorEstimado;
            entidade.Acumulado = proximo.Acumulado;
            entidade.UltimoConcurso = proximo.UltimoConcurso;
            entidade.AtualizadoEm = proximo.AtualizadoEm;
            _db.SaveChanges();
        }

        public SituacaoHistorico Situacao(TipoConcurso tipo)
        {
            var sorteios = _db.Sorteios.AsNoTracking().Where(s => s.Loteria == tipo);
            var ultimo = sorteios.Max(s => (int?)s.Sequencia) ?? 0;
            var concursos = sorteios.Select(s => s.Sequencia).Distinct().Count();
            var semNumeroOficial = sorteios.Any(s => s.NumeroConcurso == null || s.NumeroConcurso != s.Sequencia);

            // Posições são únicas e positivas: "ultimo" posições distintas = 1..ultimo.
            return new SituacaoHistorico(concursos, ultimo, ultimo > 0 && concursos == ultimo && !semNumeroOficial);
        }

        public int ContarComRateio(TipoConcurso tipo) =>
            _db.Rateios.Where(r => r.Loteria == tipo).Select(r => r.NumeroConcurso).Distinct().Count();

        private static RateioOficial ParaDominio(RateioEntidade r) =>
            new(r.Faixa, r.Descricao, r.Acertos, r.Sorteio, r.Ganhadores, r.ValorPremio);

        private static List<ConcursoOficial> Agrupar(IEnumerable<SorteioEntidade> linhas) =>
            linhas.GroupBy(s => s.Sequencia)
                .Select(g => new ConcursoOficial(
                    g.First().NumeroConcurso ?? g.Key,
                    g.First().Data,
                    g.OrderBy(s => s.Extracao).Select(s => (IReadOnlyList<int>)s.Dezenas).ToList()))
                .ToList();

        private void LimparCache(TipoConcurso tipo)
        {
            _cache.Remove(ChaveLinhas(tipo));
            _cache.Remove(ChaveCombinacoes);
        }

        private static string ChaveLinhas(TipoConcurso tipo) => "historico:linhas:" + tipo;
    }
}
