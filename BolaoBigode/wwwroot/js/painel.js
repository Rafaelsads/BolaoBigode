/* ==========================================================================
   Painel inicial — gráfico "Prêmio esperado por participante".
   Substitui o dashboard.js do Bootstrap (Chart.js 2.x, options obsoletas).
   Os dados chegam em window.BolaoBigodePainelDados, serializados pela view.
   ========================================================================== */
(function () {
  'use strict';

  var dados = window.BolaoBigodePainelDados;

  function cor(nome, padrao) {
    var valor = getComputedStyle(document.documentElement).getPropertyValue(nome);
    return valor ? valor.trim() : padrao;
  }

  function formatoMoeda(valor) {
    return new Intl.NumberFormat('pt-BR', {
      style: 'currency',
      currency: 'BRL',
      maximumFractionDigits: 0
    }).format(valor);
  }

  function iniciar() {
    var canvas = document.getElementById('graficoPremio');
    if (!canvas || !dados || !window.Chart) {
      return;
    }

    var grafico = new window.Chart(canvas, {
      type: 'bar',
      data: {
        labels: dados.rotulos,
        datasets: [{
          label: 'Prêmio esperado',
          data: dados.valores,
          backgroundColor: cor('--bb-primary', '#4338ca'),
          borderColor: cor('--bb-primary', '#4338ca'),
          borderWidth: 0,
          borderRadius: 6,
          maxBarThickness: 28
        }]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        indexAxis: 'y',
        animation: { duration: 250 },
        plugins: {
          legend: { display: false },
          tooltip: {
            callbacks: {
              label: function (contexto) {
                return ' ' + formatoMoeda(contexto.parsed.x);
              }
            },
            backgroundColor: cor('--bb-text', '#1b1f33'),
            titleColor: cor('--bb-surface', '#ffffff'),
            bodyColor: cor('--bb-surface', '#ffffff')
          }
        },
        scales: {
          x: {
            beginAtZero: true,
            grid: { color: cor('--bb-border', '#dde1ee') },
            ticks: {
              color: cor('--bb-text-muted', '#656d85'),
              callback: function (valor) {
                return formatoMoeda(valor);
              }
            }
          },
          y: {
            grid: { display: false },
            ticks: { color: cor('--bb-text', '#1b1f33') }
          }
        }
      }
    });

    // Reaplica as cores quando o tema claro/escuro muda.
    document.addEventListener('bb:tema-alterado', function () {
      var primaria = cor('--bb-primary', '#4338ca');

      grafico.data.datasets[0].backgroundColor = primaria;
      grafico.data.datasets[0].borderColor = primaria;
      grafico.options.scales.x.grid.color = cor('--bb-border', '#dde1ee');
      grafico.options.scales.x.ticks.color = cor('--bb-text-muted', '#656d85');
      grafico.options.scales.y.ticks.color = cor('--bb-text', '#1b1f33');
      grafico.options.plugins.tooltip.backgroundColor = cor('--bb-text', '#1b1f33');
      grafico.update();
    });
  }

  document.addEventListener('DOMContentLoaded', iniciar);
})();
