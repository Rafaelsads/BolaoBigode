using BolaoVille.Domain;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System;
using System.Threading.Tasks;

namespace BolaoVille.Infraestrutura
{
    /// <summary>
    /// Lê os campos <c>decimal</c> dos formulários com <see cref="ValorDigitado"/>.
    /// Sem ele, o ASP.NET em pt-BR trata o ponto como milhar em qualquer
    /// posição e grava "10.50" como 1.050,00, enquanto o navegador aceita o
    /// mesmo texto como 10,50.
    /// </summary>
    public sealed class ValorDigitadoBinder : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext contexto)
        {
            ArgumentNullException.ThrowIfNull(contexto);

            var nome = contexto.ModelName;
            var recebido = contexto.ValueProvider.GetValue(nome);

            if (recebido == ValueProviderResult.None)
            {
                return Task.CompletedTask;
            }

            contexto.ModelState.SetModelValue(nome, recebido);
            var texto = recebido.FirstValue;

            if (string.IsNullOrWhiteSpace(texto))
            {
                if (contexto.ModelMetadata.IsReferenceOrNullableType)
                {
                    contexto.Result = ModelBindingResult.Success(null);
                }
                else
                {
                    contexto.ModelState.TryAddModelError(nome,
                        contexto.ModelMetadata.ModelBindingMessageProvider.ValueMustNotBeNullAccessor(texto ?? string.Empty));
                }

                return Task.CompletedTask;
            }

            if (ValorDigitado.TryLer(texto, out var valor))
            {
                contexto.Result = ModelBindingResult.Success(valor);
            }
            else
            {
                contexto.ModelState.TryAddModelError(nome,
                    $"\"{texto.Trim()}\" não é um valor válido. Use o formato 1.234,56 (no máximo duas casas decimais).");
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>Usa o <see cref="ValorDigitadoBinder"/> em todo <c>decimal</c> e <c>decimal?</c>.</summary>
    public sealed class ValorDigitadoBinderProvider : IModelBinderProvider
    {
        private static readonly ValorDigitadoBinder Binder = new();

        public IModelBinder GetBinder(ModelBinderProviderContext contexto)
        {
            ArgumentNullException.ThrowIfNull(contexto);

            var tipo = Nullable.GetUnderlyingType(contexto.Metadata.ModelType) ?? contexto.Metadata.ModelType;
            return tipo == typeof(decimal) ? Binder : null;
        }
    }
}
