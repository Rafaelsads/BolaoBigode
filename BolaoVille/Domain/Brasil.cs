using System;
using System.Globalization;

namespace BolaoVille.Domain
{
    /// <summary>
    /// Referências do Brasil usadas em todo o sistema: o idioma (números, datas e
    /// ordem alfabética em português) e o horário de Brasília.
    /// </summary>
    public static class Brasil
    {
        public static CultureInfo Cultura { get; } = CultureInfo.GetCultureInfo("pt-BR");

        /// <summary>Ordem alfabética em português, sem diferenciar maiúsculas.</summary>
        public static StringComparer OrdemAlfabetica { get; } = StringComparer.Create(Cultura, ignoreCase: true);

        /// <summary>Momento gravado em UTC no horário de Brasília (UTC−3, sem horário de verão desde 2019).</summary>
        public static DateTime DeUtc(DateTime utc) => utc.AddHours(-3);

        /// <summary>Agora no horário de Brasília (mesma referência dos PIX do extrato), em segundos inteiros.</summary>
        public static DateTime Agora(TimeProvider relogio = null)
        {
            var agora = DeUtc(Utc(relogio));
            return new DateTime(agora.Ticks - agora.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
        }

        /// <summary>Hoje no horário de Brasília.</summary>
        public static DateOnly Hoje(TimeProvider relogio = null) => DateOnly.FromDateTime(DeUtc(Utc(relogio)));

        private static DateTime Utc(TimeProvider relogio) => (relogio ?? TimeProvider.System).GetUtcNow().UtcDateTime;
    }
}
