using Microsoft.Extensions.Logging;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos;
using System;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Dominio.UseCases.Numero.Common
{
    // Passos pos-"code" do Embedded Signup compartilhados pelo fluxo de Empresa
    // (ConectaContaMetaHandler) e de Numero (IniciaEmbeddedSignupHandler).
    public static class EmbeddedSignupMeta
    {
        // O phone_number_id chega num evento "message" do browser separado do callback do
        // FB.login, e a ordem entre os dois nao e garantida. Quando o evento se perde mas o WABA
        // veio, o WABA recem-criado pelo signup tem um numero so -- da pra descobrir por ele.
        // Com mais de um, nao chuta: escolher o errado conectaria o numero de outro uso.
        public static async Task<string?> ResolverPhoneNumberIdAsync(
            IMetaService metaService, string? phoneNumberId, string? wabaId, string accessToken, ILogger logger)
        {
            if (!string.IsNullOrEmpty(phoneNumberId) || string.IsNullOrEmpty(wabaId))
                return phoneNumberId;

            try
            {
                var numeros = await metaService.ObterNumerosMetaAsync(wabaId, accessToken);
                if (numeros.Count == 1)
                    return numeros[0].Id;

                logger.LogWarning("Embedded Signup sem phone_number_id e o WABA {WabaId} tem {Quantidade} numeros; nao da pra escolher sozinho.", wabaId, numeros.Count);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Falha ao listar os numeros do WABA {WabaId} para descobrir o phone_number_id do Embedded Signup.", wabaId);
            }

            return null;
        }

        // Numero novo sai do Embedded Signup como "Pendente": sem o POST /register com o PIN de
        // verificacao em duas etapas ele nao envia nada. Nao lanca: a conexao ja foi gravada e o
        // registro pode ser refeito depois (o caso tipico de falha e PIN diferente do que o numero
        // ja tinha). Devolve a mensagem da Meta para o front mostrar.
        public static async Task<(bool Registrado, string? Erro)> RegistrarAsync(
            IMetaService metaService, string phoneNumberId, string accessToken, string pin, ILogger logger)
        {
            try
            {
                await metaService.RegistrarNumeroAsync(phoneNumberId, accessToken, pin);
                return (true, null);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Falha ao registrar o numero {PhoneNumberId} na Meta apos o Embedded Signup.", phoneNumberId);
                return (false, ex.Message);
            }
        }
    }
}
