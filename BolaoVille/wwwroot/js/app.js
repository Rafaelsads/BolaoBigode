/* ==========================================================================
   BolãoVille — comportamento da interface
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

    // O botão existe duas vezes: no menu (telas largas) e no topo (celular).
    document.querySelectorAll('[data-bb-tema-icone]').forEach(function (icone) {
      icone.className = tema === 'dark' ? 'bi bi-sun-fill' : 'bi bi-moon-stars-fill';
    });

    document.querySelectorAll('[data-bb-tema]').forEach(function (botao) {
      botao.setAttribute('aria-pressed', tema === 'dark' ? 'true' : 'false');
      botao.setAttribute('title', tema === 'dark' ? 'Usar tema claro' : 'Usar tema escuro');
    });

    document.dispatchEvent(new CustomEvent('bb:tema-alterado', { detail: { tema: tema } }));
  }

  function iniciarTema() {
    aplicarTema(temaPreferido());

    document.querySelectorAll('[data-bb-tema]').forEach(function (botao) {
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
      formulario.addEventListener('submit', function (evento) {
        if (!formulario.checkValidity()) {
          return;
        }

        // Botões de outro formulário (atributo form) dentro deste não contam.
        var botao = evento.submitter || Array.prototype.find.call(formulario.elements, function (campo) {
          return campo.type === 'submit';
        });
        if (!botao) {
          return;
        }

        // Evita o envio em dobro (ex.: duplo clique em "Lançar"). Fica para depois
        // dos outros tratadores: se a confirmação for cancelada, o botão não trava.
        window.setTimeout(function () {
          if (evento.defaultPrevented) {
            return;
          }

          botao.disabled = true;
          botao.innerHTML = '<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span>Processando...';
        }, 0);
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
     Filtro de tabela por texto (ex.: "Procure seu nome")
     ------------------------------------------------------------------------ */
  function normalizar(texto) {
    return (texto || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().trim();
  }

  function iniciarFiltros() {
    document.querySelectorAll('[data-bb-filtro]').forEach(function (campo) {
      var tabela = document.querySelector(campo.getAttribute('data-bb-filtro'));
      if (!tabela) {
        return;
      }

      var linhas = tabela.querySelectorAll('tbody tr[data-bb-filtro-texto]');
      var vazio = tabela.parentElement.parentElement.querySelector('[data-bb-filtro-vazio]');

      campo.addEventListener('input', function () {
        var termo = normalizar(campo.value);
        var visiveis = 0;

        linhas.forEach(function (linha) {
          var mostra = !termo || normalizar(linha.getAttribute('data-bb-filtro-texto')).indexOf(termo) >= 0;
          linha.hidden = !mostra;
          if (mostra) {
            visiveis++;
          }
        });

        if (vazio) {
          vazio.hidden = visiveis > 0;
        }
      });
    });
  }

  /* ------------------------------------------------------------------------
     Confirmação antes de ações destrutivas (excluir concurso/comprovante)
     ------------------------------------------------------------------------ */
  function iniciarConfirmacoes() {
    document.querySelectorAll('form[data-bb-confirmar]').forEach(function (formulario) {
      formulario.addEventListener('submit', function (evento) {
        if (!window.confirm(formulario.getAttribute('data-bb-confirmar'))) {
          evento.preventDefault();
        }
      });
    });
  }

  /* ------------------------------------------------------------------------
     Filtros que se aplicam ao escolher (lista de concursos). Sem JavaScript,
     o botão "Filtrar" do formulário faz o mesmo.
     ------------------------------------------------------------------------ */
  function iniciarEnviarAoMudar() {
    document.querySelectorAll('form[data-bb-enviar-ao-mudar]').forEach(function (formulario) {
      formulario.addEventListener('change', function () {
        // Campos vazios ficam fora do endereço: /Concursos?loteria=Quina, e não ?loteria=Quina&situacao=&ano=.
        Array.prototype.forEach.call(formulario.elements, function (campo) {
          if (campo.name && campo.value === '') {
            campo.disabled = true;
          }
        });
        formulario.submit();
      });
    });
  }

  /* ------------------------------------------------------------------------
     "Marcar todos" (revisão dos PIX do extrato)
     ------------------------------------------------------------------------ */
  function iniciarMarcarTodos() {
    document.querySelectorAll('[data-bb-marcar-todos]').forEach(function (mestre) {
      var seletor = mestre.getAttribute('data-bb-marcar-todos');
      mestre.addEventListener('change', function () {
        document.querySelectorAll(seletor).forEach(function (caixa) {
          caixa.checked = mestre.checked;
        });
      });
    });
  }

  /* ------------------------------------------------------------------------
     Agrupar participantes: com a chave ligada, cada linha ganha uma caixa. Os
     cadastros marcados vão para o modal, onde se escolhe o nome que fica e se
     confirma a união (a mesma unificação dos possíveis duplicados). Cadastros
     num mesmo concurso não podem ser unidos: o modal avisa e não deixa confirmar.
     ------------------------------------------------------------------------ */
  function iniciarAgrupar() {
    var chave = document.querySelector('[data-bb-agrupar]');
    var modal = document.getElementById('modalAgrupar');
    var tabela = chave ? document.querySelector(chave.getAttribute('data-bb-agrupar')) : null;
    var abrir = document.querySelector('[data-bb-agrupar-abrir]');
    if (!chave || !modal || !tabela || !abrir) {
      return;
    }

    var quantos = abrir.querySelector('[data-bb-agrupar-quantos]');
    var dica = document.querySelector('[data-bb-agrupar-dica]');
    var lista = modal.querySelector('[data-bb-agrupar-lista]');
    var conflitos = modal.querySelector('[data-bb-agrupar-conflitos]');
    var confirmar = modal.querySelector('[data-bb-agrupar-confirmar]');
    var caixas = tabela.querySelectorAll('[data-bb-agrupar-item]');

    function marcadas() {
      return Array.prototype.filter.call(caixas, function (caixa) {
        return caixa.checked;
      });
    }

    function atualizar() {
      var total = marcadas().length;
      quantos.textContent = '(' + total + ')';
      abrir.disabled = total < 2;
    }

    function ligar(ligado) {
      tabela.classList.toggle('bb-agrupando', ligado);
      abrir.hidden = !ligado;
      if (dica) {
        dica.hidden = !ligado;
      }
      if (!ligado) {
        caixas.forEach(function (caixa) {
          caixa.checked = false;
        });
      }
      atualizar();
    }

    function lerConcursos(linha) {
      try {
        return JSON.parse(linha.getAttribute('data-bb-concursos') || '[]');
      } catch (erro) {
        return [];
      }
    }

    // Nomes vêm do cadastro: entram como texto, nunca como HTML.
    function opcao(cadastro, proposto) {
      var item = document.createElement('div');
      var radio = document.createElement('input');
      var oculto = document.createElement('input');
      var rotulo = document.createElement('label');
      var nome = document.createElement('span');
      var resumo = document.createElement('span');

      item.className = 'form-check';
      radio.className = 'form-check-input';
      radio.type = 'radio';
      radio.name = 'manterId';
      radio.value = cadastro.id;
      radio.id = 'manter-' + cadastro.id;
      radio.required = true;
      radio.checked = cadastro === proposto;
      oculto.type = 'hidden';
      oculto.name = 'ids';
      oculto.value = cadastro.id;
      rotulo.className = 'form-check-label';
      rotulo.htmlFor = radio.id;
      nome.className = 'fw-semibold';
      nome.textContent = cadastro.nome;
      resumo.className = 'd-block small text-body-secondary';
      resumo.textContent = cadastro.resumo;

      rotulo.appendChild(nome);
      rotulo.appendChild(resumo);
      item.appendChild(radio);
      item.appendChild(oculto);
      item.appendChild(rotulo);
      return item;
    }

    abrir.addEventListener('click', function () {
      var cadastros = marcadas().map(function (caixa) {
        var linha = caixa.closest('tr');
        return {
          id: caixa.value,
          nome: linha.getAttribute('data-bb-nome') || '',
          resumo: linha.getAttribute('data-bb-resumo') || '',
          concursos: lerConcursos(linha)
        };
      });
      if (cadastros.length < 2) {
        return;
      }

      // Proposto para ficar: o nome mais completo (o mais longo), como nos possíveis duplicados.
      var proposto = cadastros.reduce(function (maior, cadastro) {
        return cadastro.nome.trim().length > maior.nome.trim().length ? cadastro : maior;
      });

      lista.textContent = '';
      cadastros.forEach(function (cadastro) {
        lista.appendChild(opcao(cadastro, proposto));
      });

      // Dois cadastros no mesmo concurso teriam duas apostas nele: o site recusa a união.
      var avisos = [];
      cadastros.forEach(function (um, i) {
        cadastros.slice(i + 1).forEach(function (outro) {
          um.concursos.forEach(function (concurso) {
            var emComum = outro.concursos.some(function (dele) {
              return dele[0] === concurso[0];
            });
            if (emComum) {
              avisos.push(um.nome + ' e ' + outro.nome + ' estão em ' + concurso[1] + ': tire um deles desse concurso antes de unir.');
            }
          });
        });
      });

      conflitos.textContent = '';
      avisos.forEach(function (texto) {
        var paragrafo = document.createElement('p');
        paragrafo.className = 'mb-1';
        paragrafo.textContent = texto;
        conflitos.appendChild(paragrafo);
      });
      conflitos.hidden = avisos.length === 0;
      confirmar.disabled = avisos.length > 0;

      if (window.bootstrap && window.bootstrap.Modal) {
        window.bootstrap.Modal.getOrCreateInstance(modal).show();
      }
    });

    chave.addEventListener('change', function () {
      ligar(chave.checked);
    });
    tabela.addEventListener('change', function (evento) {
      if (evento.target.matches('[data-bb-agrupar-item]')) {
        atualizar();
      }
    });

    // O navegador pode restaurar a chave e as caixas ao voltar para a página.
    ligar(chave.checked);
  }

  /* ------------------------------------------------------------------------
     Vincular participantes ao concurso: "Preencher com o saldo" e "Zerar",
     o total a vincular e o saldo que fica em cada carteira (negativo em
     vermelho). Mesmas regras de leitura de ValorDigitado (C#).
     ------------------------------------------------------------------------ */
  function lerReais(texto) {
    var limpo = (texto || '').replace(/\s/g, '').replace(/^R\$/i, '');
    if (/^\d+\.\d{1,2}$/.test(limpo)) {
      return parseFloat(limpo);
    }
    if (!/^(\d+|\d{1,3}(\.\d{3})+)(,\d{1,2})?$/.test(limpo)) {
      return NaN;
    }
    return parseFloat(limpo.replace(/\./g, '').replace(',', '.'));
  }

  function reais(valor) {
    return valor.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });
  }

  function iniciarVinculacao() {
    document.querySelectorAll('form[data-bb-vinculacao]').forEach(function (formulario) {
      var campos = formulario.querySelectorAll('input[data-bb-saldo]');
      var total = formulario.querySelector('[data-bb-vinculacao-total]');

      function atualizar() {
        var soma = 0;
        campos.forEach(function (campo) {
          var valor = lerReais(campo.value);
          var linha = campo.closest('tr');
          var depois = linha ? linha.querySelector('[data-bb-saldo-depois]') : null;
          var resto = parseFloat(campo.getAttribute('data-bb-saldo')) - (isNaN(valor) ? 0 : valor);

          soma += isNaN(valor) ? 0 : valor;
          if (depois) {
            depois.textContent = reais(resto);
            depois.classList.toggle('text-danger', resto < 0);
          }
        });
        if (total) {
          total.textContent = reais(soma);
        }
      }

      formulario.querySelectorAll('[data-bb-preencher]').forEach(function (botao) {
        botao.addEventListener('click', function () {
          var comSaldo = botao.getAttribute('data-bb-preencher') === 'saldo';
          campos.forEach(function (campo) {
            var saldo = Math.max(0, parseFloat(campo.getAttribute('data-bb-saldo')));
            campo.value = (comSaldo ? saldo : 0).toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
          });
          atualizar();
        });
      });

      formulario.addEventListener('input', atualizar);
      atualizar();
    });
  }

  /* ------------------------------------------------------------------------
     Conferência dos jogos com o resultado digitado (edição do concurso).
     Destaca as dezenas sorteadas e ordena os jogos do que tem mais acertos
     para o que tem menos; empates mantêm a ordem original.
     ------------------------------------------------------------------------ */
  function lerDezenas(texto) {
    var dezenas = {};
    (texto || '').split(/[^0-9]+/).forEach(function (parte) {
      if (parte) {
        dezenas[parseInt(parte, 10)] = true;
      }
    });
    return dezenas;
  }

  /* ------------------------------------------------------------------------
     Concurso novo: ao trocar a modalidade, preenche número, data e prêmio
     com o próximo concurso da Caixa (só nos campos que o usuário não mudou)
     ------------------------------------------------------------------------ */
  function iniciarProximoConcurso() {
    document.querySelectorAll('select[data-bb-proximo]').forEach(function (seletor) {
      var campos = seletor.getAttribute('data-bb-proximo').split(',').map(function (alvo) {
        return document.querySelector(alvo);
      });

      function valores() {
        var opcao = seletor.selectedOptions ? seletor.selectedOptions[0] : null;
        var texto = opcao ? opcao.getAttribute('data-bb-proximo-valores') : null;
        return texto ? texto.split('|') : [];
      }

      // O que foi preenchido automaticamente: se o usuário mudou o campo, ele fica.
      valores().forEach(function (valor, i) {
        if (campos[i]) {
          campos[i].setAttribute('data-bb-preenchido', campos[i].value);
        }
      });

      seletor.addEventListener('change', function () {
        var novos = valores();
        campos.forEach(function (campo, i) {
          if (!campo) {
            return;
          }

          var anterior = campo.getAttribute('data-bb-preenchido');
          var intocado = campo.value === '' || campo.value === '0' || (anterior !== null && campo.value === anterior);
          if (intocado) {
            campo.value = novos[i] || '';
            campo.setAttribute('data-bb-preenchido', campo.value);
          }
        });
      });
    });
  }

  /* ------------------------------------------------------------------------
     Textos que só valem para uma modalidade: aparecem ou somem conforme
     o seletor de loteria do formulário
     ------------------------------------------------------------------------ */
  function iniciarTextosPorLoteria() {
    document.querySelectorAll('[data-bb-so-loteria]').forEach(function (elemento) {
      var seletor = document.querySelector(elemento.getAttribute('data-bb-so-loteria-campo'));
      if (!seletor) {
        return;
      }

      function atualizar() {
        elemento.hidden = seletor.value !== elemento.getAttribute('data-bb-so-loteria');
      }

      seletor.addEventListener('change', atualizar);
      atualizar();
    });
  }

  function iniciarConferencia() {
    document.querySelectorAll('[data-bb-conferir]').forEach(function (lista) {
      var campo = document.querySelector(lista.getAttribute('data-bb-conferir'));
      if (!campo) {
        return;
      }

      var resumo = lista.parentElement.querySelector('[data-bb-conferir-resumo]');
      var jogos = Array.prototype.slice.call(lista.querySelectorAll('li[data-bb-ordem]'));
      var seletorLoteria = lista.getAttribute('data-bb-conferir-loteria');
      var loteria = seletorLoteria ? document.querySelector(seletorLoteria) : null;

      // Faixas de acertos que pagam prêmio na loteria escolhida (ex.: Quina 2,3,4,5).
      function faixasPremiadas() {
        var opcao = loteria && loteria.selectedOptions ? loteria.selectedOptions[0] : null;
        return lerDezenas(opcao ? opcao.getAttribute('data-bb-faixas') : '');
      }

      function conferir() {
        var sorteadas = lerDezenas(campo.value);
        var temResultado = Object.keys(sorteadas).length > 0;
        var faixas = faixasPremiadas();
        var porAcertos = {};
        var premiados = 0;

        jogos.forEach(function (jogo) {
          var acertos = 0;
          jogo.querySelectorAll('[data-bb-dezena]').forEach(function (bola) {
            var acertou = temResultado && sorteadas[bola.getAttribute('data-bb-dezena')] === true;
            bola.classList.toggle('bb-bola--acerto', acertou);
            if (acertou) {
              acertos++;
            }
          });

          var premiado = temResultado && faixas[acertos] === true;
          if (premiado) {
            premiados++;
          }

          jogo.bbAcertos = acertos;
          var rotulo = jogo.querySelector('[data-bb-acertos]');
          if (rotulo) {
            rotulo.hidden = !temResultado;
            rotulo.textContent = acertos + (acertos === 1 ? ' acerto' : ' acertos');
            rotulo.classList.toggle('fw-semibold', acertos > 0);
            if (premiado) {
              var marca = document.createElement('span');
              marca.className = 'bb-jogo__premio';
              marca.innerHTML = '<i class="bi bi-trophy-fill" aria-hidden="true"></i> premiado';
              rotulo.appendChild(document.createTextNode(' · '));
              rotulo.appendChild(marca);
            }
          }
          jogo.classList.toggle('bb-jogo--faixa', premiado);
          if (acertos > 0) {
            porAcertos[acertos] = (porAcertos[acertos] || 0) + 1;
          }
        });

        var ordenados = jogos.slice().sort(function (a, b) {
          var diferenca = temResultado ? b.bbAcertos - a.bbAcertos : 0;
          return diferenca || a.getAttribute('data-bb-ordem') - b.getAttribute('data-bb-ordem');
        });
        ordenados.forEach(function (jogo) {
          lista.appendChild(jogo);
        });
        lista.scrollTop = 0;

        if (resumo) {
          var textoFaixas = Object.keys(porAcertos)
            .map(Number)
            .sort(function (a, b) { return b - a; })
            .map(function (n) {
              return porAcertos[n] + (porAcertos[n] === 1 ? ' jogo' : ' jogos') + ' com ' + n;
            });
          resumo.hidden = !temResultado;
          resumo.textContent = textoFaixas.length
            ? 'Conferência: ' + textoFaixas.join(' · ') + ' acerto(s)' +
              (premiados > 0 ? ', ' + premiados + ' premiado(s)' : '') + '. Jogos ordenados pelos acertos.'
            : 'Nenhum jogo contém dezenas do resultado.';
        }
      }

      campo.addEventListener('input', conferir);
      if (loteria) {
        loteria.addEventListener('change', conferir);
      }
      conferir();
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
    iniciarFiltros();
    iniciarConfirmacoes();
    iniciarEnviarAoMudar();
    iniciarMarcarTodos();
    iniciarVinculacao();
    iniciarAgrupar();
    iniciarConferencia();
    iniciarProximoConcurso();
    iniciarTextosPorLoteria();

    // Tooltips declarados no HTML (no Bootstrap 5 são opt-in).
    if (window.bootstrap && window.bootstrap.Tooltip) {
      document.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(function (elemento) {
        window.bootstrap.Tooltip.getOrCreateInstance(elemento);
      });
    }
  });

  // Exposto para uso no console e por telas específicas.
  window.BolaoVille = {
    aplicarTema: aplicarTema,
    temaAtual: function () {
      return document.documentElement.getAttribute('data-bs-theme');
    }
  };
})();
