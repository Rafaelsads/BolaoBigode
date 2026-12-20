using System;

namespace BolaoVille.Domain.Bolao
{
    /// <summary>
    /// Limite de aporte por participante em cada concurso (cláusula 3 do
    /// contrato). O sistema só avisa quando alguém passa dele: o PIX já foi
    /// feito, e o administrador combina com a pessoa o que fazer com o excedente.
    /// </summary>
    public static class LimiteAporte
    {
        /// <summary>Valor do contrato: R$ 400,00 por participante em cada concurso.</summary>
        public const decimal DoContrato = 400m;

        /// <summary>
        /// Quanto <paramref name="cota"/> (o valor apostado no concurso) passa de
        /// <paramref name="limite"/>. Zero para o administrador, que é isento, e
        /// com limite zero ou negativo (aviso desligado).
        /// </summary>
        public static decimal Excedente(decimal cota, decimal limite, bool administrador) =>
            administrador || limite <= 0 ? 0 : Math.Max(0, cota - limite);
    }
}
