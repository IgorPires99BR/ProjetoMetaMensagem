using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjetoMetaMensagem.Servico.Configuration;
using System.Security.Cryptography;
using System.Text;

namespace ProjetoMetaMensagem.WebAPI.Controllers.Cobranca
{
    // Mecanismo de seguranca exigido pelo Asaas para o BaaS: antes de cada saque feito pela API
    // (transferencia, Pix, pagamento de conta, recarga) na conta da plataforma ou numa subconta,
    // o Asaas pergunta aqui se aprova. Esta API nunca faz saque -- so cria cobranca e subconta --
    // entao todo pedido e de alguem usando uma chave vazada e e RECUSADO.
    //
    // No painel deixe DESLIGADOS "Validar também saques via interface" (senao o saque manual das
    // empresas no app do Asaas seria recusado), "estornos Pix" e "Splits de Pagamento" (senao o
    // repasse de toda cobranca paga voltaria para a plataforma).
    //
    // Se um dia a API passar a sacar, aprove so o que ela mesma registrou (id + valor + destino).
    public class AsaasAutorizacaoSaqueController : ControllerBase
    {
        private readonly AsaasConfiguration _config;
        private readonly ILogger<AsaasAutorizacaoSaqueController> _logger;

        public AsaasAutorizacaoSaqueController(IOptions<AsaasConfiguration> config, ILogger<AsaasAutorizacaoSaqueController> logger)
        {
            _config = config.Value;
            _logger = logger;
        }

        [AllowAnonymous]
        [DisableRateLimiting]
        [HttpPost("api/webhook/asaas/autorizacao-saque")]
        public async Task<IActionResult> Autorizar()
        {
            string corpo;
            using (var leitor = new StreamReader(Request.Body, Encoding.UTF8))
            {
                corpo = await leitor.ReadToEndAsync();
            }

            string? tipo = null, id = null, valor = null;
            try
            {
                var pedido = JObject.Parse(corpo);
                tipo = pedido["type"]?.ToString();
                var operacao = pedido.Properties().FirstOrDefault(p => p.Name != "type")?.Value as JObject;
                id = operacao?["id"]?.ToString();
                valor = operacao?["value"]?.ToString();
            }
            catch (JsonException)
            {
            }

            var tokenOk = !string.IsNullOrWhiteSpace(_config.AutorizacaoSaqueToken)
                          && TokenConfere(Request.Headers["asaas-access-token"].ToString(), _config.AutorizacaoSaqueToken);

            // Error: um saque pedido pela API com a chave da plataforma ou de subconta e o sinal de
            // chave vazada. Mesmo com token invalido a resposta e REFUSED (200): status de erro so
            // faria o Asaas tentar de novo.
            _logger.LogError("AsaasPix: saque via API RECUSADO (tipo {Tipo}, id {Id}, valor {Valor}, token {Token}). Nenhum saque sai por esta API: confira se a chave foi vazada.",
                tipo, id, valor, tokenOk ? "ok" : "invalido");

            return Ok(new { status = "REFUSED", refuseReason = "Saques pela API não são permitidos nesta conta." });
        }

        // Comparacao em tempo fixo: == vaza pelo tempo de resposta o quanto do token o atacante acertou.
        private static bool TokenConfere(string recebido, string esperado)
        {
            if (string.IsNullOrEmpty(recebido)) return false;
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(recebido), Encoding.UTF8.GetBytes(esperado));
        }
    }
}
