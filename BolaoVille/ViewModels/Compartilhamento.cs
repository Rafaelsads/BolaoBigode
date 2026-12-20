using BolaoVille.Domain;
using BolaoVille.Domain.Bolao;
using System;
using System.Globalization;

namespace BolaoVille.ViewModels
{
    /// <summary>
    /// Compartilhar o concurso no WhatsApp: só um link (wa.me) que abre o
    /// aplicativo com a mensagem pronta, e quem compartilha escolhe o grupo.
    /// Sem nomes de participantes: o resumo traz só quantos são e os totais.
    /// </summary>
    public static class Compartilhamento
    {
        private static readonly CultureInfo Cultura = Brasil.Cultura;

        /// <summary>Participantes, arrecadado e prêmio em uma linha (também a prévia do link da planilha).</summary>
        public static string Resumo(Concurso concurso)
        {
            ArgumentNullException.ThrowIfNull(concurso);

            return $"{concurso.Participantes.Count} participante(s) · {concurso.TotalArrecadado.ToString("C", Cultura)} arrecadado" +
                $" · prêmio {concurso.Premio.ToString("C", Cultura)}";
        }

        /// <summary>Mensagem para o grupo: o concurso, o resumo e o link da planilha.</summary>
        /// <param name="linkPlanilha">Endereço completo da planilha do concurso (/planilha/{id}).</param>
        public static string Mensagem(Concurso concurso, string linkPlanilha)
        {
            ArgumentNullException.ThrowIfNull(concurso);

            var sorteio = concurso.DataSorteio is DateOnly data ? $", sorteio em {data.ToString("dd/MM/yyyy", Cultura)}" : string.Empty;
            return $"*{concurso.Titulo}* ({concurso.Nome}{sorteio})\n{Resumo(concurso)}\nPlanilha: {linkPlanilha}";
        }

        /// <summary>Link que abre o WhatsApp com a mensagem pronta, para escolher o contato ou o grupo.</summary>
        public static string WhatsApp(string mensagem) => "https://wa.me/?text=" + Uri.EscapeDataString(mensagem ?? string.Empty);
    }
}
