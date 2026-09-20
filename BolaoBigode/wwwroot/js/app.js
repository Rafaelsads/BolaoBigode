/* ==========================================================================
   Bolão no Bigode — comportamento da interface
   Substitui o dashboard.js (exemplo do Bootstrap) e o site.js vazio.
   Sem dependência de jQuery: usa apenas Bootstrap 5 e APIs nativas.
   ========================================================================== */
(function () {
  'use strict';

  var CHAVE_TEMA = 'bb-tema';

  /* ------------------------------------------------------------------------
     Tema claro/escuro
     ------------------------------------------------------------------------ */
  function temaPreferido() {
    var salvo = null;
    try {
      salvo = window.localStorage.getItem(CHAVE_TEMA);
    } catch (erro) {
      salvo = null;
    }

    if (salvo === 'light' || salvo === 'dark') {
      return salvo;
    }

    return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches
      ? 'dark'
      : 'light';
  }

  function aplicarTema(tema) {
    document.documentElement.setAttribute('data-bs-theme', tema);

    var icone = document.querySelector('[data-bb-tema-icone]');
    if (icone) {
      icone.className = tema === 'dark' ? 'bi bi-sun-fill' : 'bi bi-moon-stars-fill';
    }

    var botao = document.querySelector('[data-bb-tema]');
    if (botao) {
      botao.setAttribute('aria-pressed', tema === 'dark' ? 'true' : 'false');
      botao.setAttribute('title', tema === 'dark' ? 'Usar tema claro' : 'Usar tema escuro');
    }

    document.dispatchEvent(new CustomEvent('bb:tema-alterado', { detail: { tema: tema } }));
  }

  function iniciarTema() {
    aplicarTema(temaPreferido());

    var botao = document.querySelector('[data-bb-tema]');
    if (!botao) {
      return;
    }

    botao.addEventListener('click', function () {
      var atual = document.documentElement.getAttribute('data-bs-theme');
      var novo = atual === 'dark' ? 'light' : 'dark';

      try {
        window.localStorage.setItem(CHAVE_TEMA, novo);
      } catch (erro) {
        /* armazenamento indisponível: segue apenas em memória */
      }

      aplicarTema(novo);
    });
  }


  /* ------------------------------------------------------------------------
     Copiar conteúdo (ex.: script para o site da Caixa)
     ------------------------------------------------------------------------ */
  function iniciarCopiar() {
    document.querySelectorAll('[data-bb-copiar]').forEach(function (botao) {
      botao.addEventListener('click', function () {
        var alvo = document.querySelector(botao.getAttribute('data-bb-copiar'));
        if (!alvo) {
          return;
        }

        var texto = typeof alvo.value === 'string' ? alvo.value : alvo.textContent;
        var feedback = botao.parentElement
          ? botao.parentElement.querySelector('.bb-copiar-feedback')
          : null;

        copiar(texto).then(function () {
          if (feedback) {
            feedback.hidden = false;
            window.setTimeout(function () { feedback.hidden = true; }, 2500);
          }
        });
      });
    });
  }

  function copiar(texto) {
    if (navigator.clipboard && window.isSecureContext) {
      return navigator.clipboard.writeText(texto);
    }

    // Alternativa para contextos não seguros (http acessado de outra máquina).
    return new Promise(function (resolve) {
      var area = document.createElement('textarea');
      area.value = texto;
      area.setAttribute('readonly', 'readonly');
      area.style.position = 'fixed';
      area.style.opacity = '0';
      document.body.appendChild(area);
      area.select();

      try {
        document.execCommand('copy');
      } catch (erro) {
        /* sem suporte: o usuário ainda pode copiar manualmente */
      }

      document.body.removeChild(area);
      resolve();
    });
  }

  /* ------------------------------------------------------------------------
     Estado de carregamento dos formulários de processamento
     ------------------------------------------------------------------------ */
  function iniciarFormularios() {
    document.querySelectorAll('form[data-bb-processar]').forEach(function (formulario) {
      formulario.addEventListener('submit', function () {
        if (!formulario.checkValidity()) {
          return;
        }

        var botao = formulario.querySelector('[type="submit"]');
        if (!botao) {
          return;
        }

        botao.disabled = true;
        botao.innerHTML = '<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span>Processando...';
      });
    });
  }

  /* ------------------------------------------------------------------------
     Abas: preserva a aba escolhida no endereço (#id)
     ------------------------------------------------------------------------ */
  function iniciarAbas() {
    var abas = document.querySelectorAll('[data-bb-tabs] [data-bs-toggle="tab"]');
    if (!abas.length) {
      return;
    }

    var hash = window.location.hash;
    if (hash) {
      var alvo = document.querySelector(
        '[data-bb-tabs] [data-bs-toggle="tab"][href="' + hash + '"]'
      );
      if (alvo && window.bootstrap && window.bootstrap.Tab) {
        window.bootstrap.Tab.getOrCreateInstance(alvo).show();
      }
    }

    abas.forEach(function (aba) {
      aba.addEventListener('shown.bs.tab', function (evento) {
        var href = evento.target.getAttribute('href');
        if (href && history.replaceState) {
          history.replaceState(null, '', href);
        }
      });
    });
  }

  /* ------------------------------------------------------------------------
     Inicialização
     ------------------------------------------------------------------------ */
  document.addEventListener('DOMContentLoaded', function () {
    iniciarTema();
    iniciarCopiar();
    iniciarFormularios();
    iniciarAbas();

    // Tooltips declarados no HTML (no Bootstrap 5 são opt-in).
    if (window.bootstrap && window.bootstrap.Tooltip) {
      document.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(function (elemento) {
        window.bootstrap.Tooltip.getOrCreateInstance(elemento);
      });
    }
  });

  // Exposto para uso no console e por telas específicas.
  window.BolaoBigode = {
    aplicarTema: aplicarTema,
    temaAtual: function () {
      return document.documentElement.getAttribute('data-bs-theme');
    }
  };
})();
