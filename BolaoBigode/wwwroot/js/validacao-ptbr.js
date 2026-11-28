/* Validação no navegador com números no formato brasileiro ("1.020,50").
   O jquery-validation só aceita ponto como separador decimal por padrão. */
(function ($) {
  'use strict';

  if (!$ || !$.validator) {
    return;
  }

  function paraNumero(valor) {
    var texto = String(valor).replace(/\s/g, '').replace(/^R\$/, '');
    if (texto.indexOf(',') >= 0) {
      texto = texto.replace(/\./g, '').replace(',', '.');
    } else if (/^-?\d{1,3}(\.\d{3})+$/.test(texto)) {
      texto = texto.replace(/\./g, '');  // "230.000.000": pontos de milhar
    }
    return texto;
  }

  $.validator.methods.number = function (valor, elemento) {
    return this.optional(elemento) || /^-?\d+(\.\d+)?$/.test(paraNumero(valor));
  };

  $.validator.methods.range = function (valor, elemento, limites) {
    var numero = parseFloat(paraNumero(valor));
    return this.optional(elemento) || (numero >= limites[0] && numero <= limites[1]);
  };
})(window.jQuery);
