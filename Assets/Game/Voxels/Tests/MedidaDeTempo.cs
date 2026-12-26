using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// O tempo num teste de carga é uma medida, não uma regra: com outros programas na máquina o relógio
    /// de parede cresce dez vezes sem o jogo ter mudado. Aqui o tempo de parede, o de processador e o alvo
    /// ficam registrados ([Medida], sempre), e o teste só falha quando o tempo de PROCESSADOR da linha
    /// principal (que não conta a espera pelos outros programas) passa do alvo por uma margem grande.
    /// As regras do jogo no mesmo teste continuam em Assert comum.
    /// </summary>
    public static class MedidaDeTempo
    {
        /// <summary>Quantas vezes o alvo a média de processador tem de passar para o teste falhar.</summary>
        public const double MargemDeFalha = 5.0;

        /// <summary>Registra a média (ms por quadro) contra o alvo e os quadros lentos contra os aceitos.</summary>
        public static void Conferir(string oQue, double media, double processador, double alvo, int lentos, int lentosAceitos, int quadros)
        {
            bool dentro = media < alvo && lentos <= lentosAceitos;
            Debug.Log($"[Medida] {(dentro ? "dentro do alvo" : "FORA DO ALVO")}: {oQue}: {media:0.00} ms de parede, {processador:0.00} ms de processador (alvo {alvo:0.0}); "
                      + $"{lentos} de {quadros} quadros acima de 16 ms (alvo {lentosAceitos})");
            Assert.Less(processador, alvo * MargemDeFalha, $"{oQue}: {processador:0.00} ms de processador é {processador / alvo:0.0}× o alvo; carga da máquina não explica tanto");
        }

        /// <summary>Milissegundos de processador gastos até agora por esta linha de execução. O Windows os
        /// conta em fatias de uns 16 ms: vale a soma de muitos quadros, não um só.</summary>
        public static double ProcessadorMs()
        {
#if UNITY_EDITOR_WIN
            if (GetThreadTimes(GetCurrentThread(), out _, out _, out long nucleo, out long usuario)) return (nucleo + usuario) / 1e4;
#endif
            return System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

#if UNITY_EDITOR_WIN
        [DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool GetThreadTimes(System.IntPtr linha, out long criada, out long acabou, out long nucleo, out long usuario);
#endif
    }
}
