using BolaoBigode.Domain.Loterias;
using BolaoBigode.Services.Geracao;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BolaoBigode.Data
{
    /// <summary>
    /// Lê o histórico dos arquivos texto (<see cref="HistoricoOptions.Diretorio"/>).
    /// Desde a ida para o banco, é usado só como carga inicial da tabela
    /// <c>sorteios</c> (<see cref="HistoricoCargaInicial"/>) e nos testes.
    /// </summary>
    public class HistoricoArquivoRepository : IHistoricoSorteiosRepository
    {
        private readonly string _diretorio;
        private readonly ConcurrentDictionary<string, ArquivoEmCache> _cache = new(StringComparer.OrdinalIgnoreCase);

        public HistoricoArquivoRepository(string diretorio)
        {
            if (string.IsNullOrWhiteSpace(diretorio))
            {
                throw new ArgumentException("Informe o diretório do histórico de sorteios.", nameof(diretorio));
            }

            _diretorio = diretorio;
        }

        public IReadOnlyList<string> ObterLinhas(TipoConcurso tipo)
        {
            var arquivos = CatalogoLoterias.Obter(tipo).ArquivosHistorico;

            if (arquivos.Count == 1)
            {
                return LerArquivo(arquivos[0]);
            }

            // Mais de um sorteio por concurso (Dupla Sena): intercala as linhas
            // para manter a ordem cronológica. Arquivos de tamanhos diferentes
            // não derrubam a leitura: as linhas que sobram entram no final.
            var listas = arquivos.Select(LerArquivo).ToList();
            var maior = listas.Max(l => l.Count);
            var resultado = new List<string>(listas.Sum(l => l.Count));

            for (var i = 0; i < maior; i++)
            {
                foreach (var lista in listas)
                {
                    if (i < lista.Count)
                    {
                        resultado.Add(lista[i]);
                    }
                }
            }

            return resultado;
        }

        /// <summary>
        /// Linhas de cada arquivo da modalidade, sem intercalar: uma lista por
        /// extração (Dupla Sena tem duas), do sorteio mais recente para o mais antigo.
        /// </summary>
        public IReadOnlyList<IReadOnlyList<string>> ObterLinhasPorExtracao(TipoConcurso tipo) =>
            CatalogoLoterias.Obter(tipo).ArquivosHistorico.Select(LerArquivo).ToList();

        public IReadOnlySet<string> ObterCombinacoesHistoricas()
        {
            var combinacoes = new HashSet<string>(StringComparer.Ordinal);

            if (!Directory.Exists(_diretorio))
            {
                return combinacoes;
            }

            foreach (var caminho in Directory.EnumerateFiles(_diretorio, "*.txt"))
            {
                foreach (var linha in LerArquivo(Path.GetFileName(caminho)))
                {
                    if (TentarLerDezenas(linha, out var dezenas))
                    {
                        combinacoes.Add(CombinacaoHelper.ObterChave(dezenas));
                    }
                }
            }

            return combinacoes;
        }

        private IReadOnlyList<string> LerArquivo(string nomeArquivo)
        {
            var caminho = Path.Combine(_diretorio, nomeArquivo);

            try
            {
                if (!File.Exists(caminho))
                {
                    return Array.Empty<string>();
                }

                var alteradoEm = File.GetLastWriteTimeUtc(caminho);

                if (_cache.TryGetValue(caminho, out var emCache) && emCache.AlteradoEm == alteradoEm)
                {
                    return emCache.Linhas;
                }

                var linhas = File.ReadLines(caminho)
                                 .Select(l => l.Trim())
                                 .Where(l => l.Length > 0)
                                 .ToArray();

                _cache[caminho] = new ArquivoEmCache(alteradoEm, linhas);
                return linhas;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new InvalidOperationException(
                    $"Não foi possível ler o arquivo de histórico \"{nomeArquivo}\".", ex);
            }
        }

        private static bool TentarLerDezenas(string linha, out List<int> dezenas)
        {
            dezenas = new List<int>();

            foreach (var parte in linha.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(parte, out var numero))
                {
                    return false;
                }

                dezenas.Add(numero);
            }

            return dezenas.Count > 0;
        }

        private sealed record ArquivoEmCache(DateTime AlteradoEm, IReadOnlyList<string> Linhas);
    }

    /// <summary>Configuração da seção <c>Historico</c> do appsettings.</summary>
    public class HistoricoOptions
    {
        public const string Secao = "Historico";

        /// <summary>Pasta dos arquivos usados na carga inicial, relativa à raiz do conteúdo.</summary>
        public string Diretorio { get; set; } = "JogosAnteriores";
    }
}
