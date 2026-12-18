/* Validação no navegador com números no formato brasileiro ("1.020,50").
   O jquery-validation só aceita ponto como separador decimal por padrão.
   As regras são as mesmas do servidor (Domain/ValorDigitado.cs): o ponto é
   milhar quando seguido de três dígitos ("1.234") e decimal com um ou dois
   ("10.50" = 10,50); o resto (ex.: "1.2.3", "10,555") é recusado. */
(function ($) {
  'use strict';

  if (!$ || !$.validator) {
    return;
  }

  /** Converte para o formato do parseFloat ("1234.56"); '' quando não é um valor válido. */
  function paraNumero(valor) {
    var texto = String(valor).replace(/\s/g, '').replace(/^R\$/i, '');
    var sinal = '';
    if (texto.charAt(0) === '-') {
      sinal = '-';
      texto = texto.slice(1);
    }

    var m = /^(\d+|\d{1,3}(?:\.\d{3})+)(?:,(\d{1,2}))?$/.exec(texto) || /^(\d+)\.(\d{1,2})$/.exec(texto);
    if (!m) {
      return '';
    }

    return sinal + m[1].replace(/\./g, '') + (m[2] ? '.' + m[2] : '');
  }

  $.validator.methods.number = function (valor, elemento) {
    return this.optional(elemento) || paraNumero(valor) !== '';
  };

  $.validator.methods.range = function (valor, elemento, limites) {
    var texto = paraNumero(valor);
    var numero = parseFloat(texto);
    return this.optional(elemento) || (texto !== '' && numero >= limites[0] && numero <= limites[1]);
  };
})(window.jQuery);
