using Microsoft.AspNetCore.Mvc;

namespace BolaoVille.Controllers
{
    public static class RedirecionamentosAdmin
    {
        /// <summary>Volta para a tela do concurso na administração, no cartão (âncora) informado.</summary>
        public static RedirectToActionResult VoltarAoConcurso(this Controller controller, string id, string cartao = null) =>
            controller.RedirectToAction(nameof(AdminController.Editar), "Admin", new { id }, cartao);
    }
}
