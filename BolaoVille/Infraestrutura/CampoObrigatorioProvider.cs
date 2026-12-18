using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace BolaoVille.Infraestrutura
{
    /// <summary>
    /// Campos de tipo valor (decimal, int, enum, bool) são sempre obrigatórios
    /// para o ASP.NET, que valida no navegador com a mensagem em inglês
    /// "The X field is required." quando o campo não tem <c>[Required]</c>.
    /// Este provedor dá a esses campos um <c>[Required]</c> com a mensagem em português.
    /// </summary>
    public sealed class CampoObrigatorioProvider : IValidationMetadataProvider
    {
        public const string Mensagem = "O campo {0} é obrigatório.";

        public void CreateValidationMetadata(ValidationMetadataProviderContext contexto)
        {
            ArgumentNullException.ThrowIfNull(contexto);

            var tipo = contexto.Key.ModelType;
            if (contexto.Key.MetadataKind != ModelMetadataKind.Property
                || !tipo.IsValueType
                || Nullable.GetUnderlyingType(tipo) != null
                || contexto.ValidationMetadata.ValidatorMetadata.OfType<RequiredAttribute>().Any())
            {
                return;
            }

            contexto.ValidationMetadata.ValidatorMetadata.Add(new RequiredAttribute { ErrorMessage = Mensagem });
        }
    }
}
