using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Geracao;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Data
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

        /// <summary>Remove o concurso mais recente (para corrigir um lançamento errado).</summary>
        bool RemoverUltimo(TipoConcurso tipo);

        /// <summary>
        /// Indica se o resultado já está no histórico: mesmo número de concurso
        /// ou mesmas dezenas entre os sorteios mais recentes.
        /// </summary>
        bool Contem(TipoConcurso tipo, int? numeroConcurso, int[] dezenas);
    }

    /// <summary>
    /// Histórico de sorteios no PostgreSQL (tabela <c>sorteios</c>). As leituras
    /// usadas pela geração ficam em cache e são descartadas a cada alteração.
    /// </summary>
    public class HistoricoSorteiosRepository : IHistoricoSorteiosRepository, IHistoricoSorteiosAdmin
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

            var sequencia = (_db.Sorteios.Where(s => s.Loteria == tipo).Max(s => (int?)s.Sequencia) ?? 0) + 1;
            var agora = DateTime.UtcNow;

            for (var i = 0; i < extracoes.Count; i++)
            {
                _db.Sorteios.Add(new SorteioEntidade
                {
                    Loteria = tipo,
                    Sequencia = sequencia,
                    Extracao = (short)(i + 1),
                    Dezenas = extracoes[i],
                    NumeroConcurso = numeroConcurso,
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

            _db.Sorteios.Where(s => s.Loteria == tipo && s.Sequencia == ultima).ExecuteDelete();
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

        private void LimparCache(TipoConcurso tipo)
        {
            _cache.Remove(ChaveLinhas(tipo));
            _cache.Remove(ChaveCombinacoes);
        }

        private static string ChaveLinhas(TipoConcurso tipo) => "historico:linhas:" + tipo;
    }
}
