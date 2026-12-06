using Npgsql;
using System;

namespace BolaoBigode.Data
{
    /// <summary>
    /// Converte a URL do PostgreSQL dada pelos provedores de hospedagem
    /// (ex.: <c>DATABASE_URL</c> do Railway, no formato
    /// <c>postgresql://usuario:senha@host:5432/banco</c>) para a connection
    /// string do Npgsql, que não aceita esse formato.
    /// </summary>
    public static class ConexaoBanco
    {
        /// <returns><c>null</c> quando a URL está vazia.</returns>
        /// <exception cref="FormatException">A URL não é de um banco PostgreSQL.</exception>
        public static string DeUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return null;
            }

            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
                || (uri.Scheme != "postgres" && uri.Scheme != "postgresql")
                || string.IsNullOrEmpty(uri.Host))
            {
                throw new FormatException("DATABASE_URL deve estar no formato postgresql://usuario:senha@host:porta/banco.");
            }

            var credenciais = uri.UserInfo.Split(':', 2);
            var conexao = new NpgsqlConnectionStringBuilder
            {
                Host = uri.Host,
                Port = uri.IsDefaultPort || uri.Port <= 0 ? 5432 : uri.Port,
                Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
                Username = Uri.UnescapeDataString(credenciais[0]),
                Password = credenciais.Length > 1 ? Uri.UnescapeDataString(credenciais[1]) : null
            };

            // Repassa parâmetros como ?sslmode=require.
            foreach (var parametro in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var partes = parametro.Split('=', 2);
                if (partes.Length == 2 && partes[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase)
                    && Enum.TryParse<SslMode>(Uri.UnescapeDataString(partes[1]).Replace("-", string.Empty), true, out var ssl))
                {
                    conexao.SslMode = ssl;
                }
            }

            return conexao.ConnectionString;
        }
    }
}
