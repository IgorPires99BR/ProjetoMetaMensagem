using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;
using System;

namespace ProjetoMetaMensagem.Dominio.UseCases.Empresa.ConectaContaMeta
{
    // Provisiona a propria conta Meta de uma empresa (Embedded Signup a nivel de Empresa,
    // nao de Numero -- ver IniciaEmbeddedSignupCommand pro fluxo que so conecta mais um numero
    // numa empresa que ja tem WabaId/PhoneNumberId/MetaAccessToken proprios). Roda pela conta
    // de plataforma ou pelo admin da propria empresa: quem pagou o plano conecta o numero dele
    // sem depender da equipe. O EmpresaAccessFilter prende o admin do cliente a propria EmpresaId.
    public class ConectaContaMetaCommand : IRequest<Response<ConectaContaMetaResult>>
    {
        public Guid EmpresaId { get; set; }
        public string Code { get; set; }

        // Vem do evento "message" (WA_EMBEDDED_SIGNUP) que a Meta dispara no browser --
        // mesmo mecanismo do fluxo de Numero, ver numeros.component.ts.
        public string? PhoneNumberId { get; set; }
        public string? WabaId { get; set; }

        // PIN de verificacao em duas etapas, usado no POST /register do numero.
        public string? Pin { get; set; }

        public bool SolicitantePodeConectar { get; set; }
    }
}
