using BolaoBigode.Domain.Loterias;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;

namespace BolaoBigode.Data
{
    /// <summary>
    /// Carrega na tabela <c>sorteios</c> o histórico dos arquivos texto
    /// (pasta JogosAnteriores) para cada loteria que ainda não tem sorteios no
    /// banco. Executa ao iniciar a aplicação; depois da primeira carga não faz nada.
    /// </summary>
    public static class HistoricoCargaInicial
    {
        /// <param name="loterias">Modalidades a carregar (padrão: todas).</param>
        public static void Executar(BolaoDbContext db, HistoricoArquivoRepository arquivos, ILogger logger, IEnumerable<Loteria> loterias = null)
        {
            foreach (var loteria in loterias ?? CatalogoLoterias.Todas)
            {
                if (db.Sorteios.Any(s => s.Loteria == loteria.Tipo))
                {
                    continue;
                }

                var sorteios = Montar(loteria.Tipo, arquivos.ObterLinhasPorExtracao(loteria.Tipo), out var ignoradas);

                if (sorteios.Count == 0)
                {
                    continue;
                }

                db.Sorteios.AddRange(sorteios);
                db.SaveChanges();
                db.ChangeTracker.Clear();

                logger.LogInformation(
                    "Histórico de {Loteria} carregado no banco: {Total} sorteio(s){Ignoradas}.",
                    loteria.Nome, sorteios.Count, ignoradas > 0 ? $", {ignoradas} linha(s) inválida(s) ignorada(s)" : string.Empty);
            }
        }

        /// <summary>
        /// Converte as linhas (mais recente primeiro) em sorteios com sequência
        /// cronológica: a última linha do arquivo vira a sequência 1.
        /// </summary>
        public static List<SorteioEntidade> Montar(TipoConcurso tipo, IReadOnlyList<IReadOnlyList<string>> extracoes, out int ignoradas)
        {
            var resultado = new List<SorteioEntidade>();
            var agora = DateTime.UtcNow;
            ignoradas = 0;

            for (var e = 0; e < extracoes.Count; e++)
            {
                var linhas = extracoes[e];

                for (var i = 0; i < linhas.Count; i++)
                {
                    var dezenas = Ler(linhas[i]);

                    if (dezenas == null)
                    {
                        ignoradas++;
                        continue;
                    }

                    resultado.Add(new SorteioEntidade
                    {
                        Loteria = tipo,
                        Sequencia = linhas.Count - i,
                        Extracao = (short)(e + 1),
                        Dezenas = dezenas,
                        CriadoEm = agora
                    });
                }
            }

            return resultado;
        }

        /// <summary>Mantém a ordem e as repetições (milhar do Jogo dos Animais).</summary>
        private static int[] Ler(string linha)
        {
            var partes = linha.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var dezenas = new int[partes.Length];

            for (var i = 0; i < partes.Length; i++)
            {
                if (!int.TryParse(partes[i], out dezenas[i]) || dezenas[i] < 0)
                {
                    return null;
                }
            }

            return dezenas.Length > 0 ? dezenas : null;
        }
    }
}
