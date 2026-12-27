
namespace BolaoVille.ViewModels
{
    public class ErrorViewModel
    {
        public string RequestId { get; set; }

        /// <summary>Código HTTP (404, 500...) quando a página é exibida por status code.</summary>
        public int? StatusCode { get; set; }

        public bool NaoEncontrado => StatusCode == 404;

        /// <summary>Limite de envios atingido (429): tentar de novo em alguns minutos.</summary>
        public bool MuitosEnvios => StatusCode == 429;

        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
