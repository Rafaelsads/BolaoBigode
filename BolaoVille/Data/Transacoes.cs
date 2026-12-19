using Microsoft.EntityFrameworkCore;
using System;

namespace BolaoVille.Data
{
    internal static class Transacoes
    {
        /// <summary>
        /// Executa as alterações em uma transação: tudo ou nada (PIX, aposta e
        /// carteira nunca ficam pela metade). Usa a estratégia de repetição do
        /// Npgsql, que exige transações dentro dela; o rastreamento é limpo a
        /// cada tentativa para não gravar em dobro o que ficou da anterior.
        /// </summary>
        public static T EmTransacao<T>(this BolaoDbContext db, Func<T> acao)
        {
            return db.Database.CreateExecutionStrategy().Execute(() =>
            {
                db.ChangeTracker.Clear();
                using var transacao = db.Database.BeginTransaction();
                var resultado = acao();
                transacao.Commit();
                return resultado;
            });
        }

        public static void EmTransacao(this BolaoDbContext db, Action acao) => db.EmTransacao(() => { acao(); return 0; });
    }
}
