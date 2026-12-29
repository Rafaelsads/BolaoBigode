using System;

namespace BolaoVille.Domain.Bolao
{
    /// <summary>
    /// Versão em vigor do contrato e das regras do bolão. É a versão gravada no
    /// aceite de cada participante: sempre que o texto do contrato
    /// (Views/Home/Contrato.cshtml) ou das regras (Views/Home/Regras.cshtml)
    /// mudar, atualize <see cref="Atual"/> e <see cref="Data"/>.
    /// </summary>
    public static class VersaoRegras
    {
        /// <summary>Identificador gravado no aceite (data da versão, aaaa-mm-dd).</summary>
        public const string Atual = "2026-12-29";

        /// <summary>Data em que a versão passou a valer.</summary>
        public static readonly DateOnly Data = new(2026, 12, 29);

        /// <summary>Tamanho máximo do identificador (o da coluna no banco).</summary>
        public const int TamanhoMaximo = 20;

        /// <summary>"29 de dezembro de 2026".</summary>
        public static string DataPorExtenso => Data.ToString("d 'de' MMMM 'de' yyyy", Brasil.Cultura);
    }

    /// <summary>
    /// Aceite das regras registrado pelo participante no site, antes de enviar o
    /// valor: quem aceitou, qual versão e quando. Serve de prova do acordo (a
    /// divisão do prêmio foi combinada antes da aposta).
    /// </summary>
    /// <param name="AceitoEm">Momento do aceite (UTC).</param>
    public record AceiteRegras(long Id, string Nome, string Versao, DateTime AceitoEm)
    {
        /// <summary>O aceite é da versão em vigor.</summary>
        public bool VersaoAtual => Versao == VersaoRegras.Atual;
    }
}
