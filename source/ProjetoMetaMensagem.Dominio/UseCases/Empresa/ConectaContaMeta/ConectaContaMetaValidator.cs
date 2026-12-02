using FluentValidation;

namespace ProjetoMetaMensagem.Dominio.UseCases.Empresa.ConectaContaMeta
{
    public class ConectaContaMetaValidator : AbstractValidator<ConectaContaMetaCommand>
    {
        public ConectaContaMetaValidator()
        {
            RuleFor(x => x.EmpresaId)
                .NotEmpty().WithMessage("Não foi possível identificar a empresa.");

            RuleFor(x => x.Code)
                .NotEmpty().WithMessage("Código de autorização da Meta não informado.");

            // O phone_number_id pode faltar (o evento do browser se perdeu) e e descoberto pelo
            // WABA no handler; sem os dois nao ha como saber qual numero conectar.
            RuleFor(x => x.WabaId)
                .NotEmpty().When(x => string.IsNullOrEmpty(x.PhoneNumberId))
                .WithMessage("A Meta não retornou a conta do WhatsApp (waba_id) nem o número. Tente conectar novamente.");

            RuleFor(x => x.Pin)
                .NotEmpty().WithMessage("Informe o PIN de 6 dígitos para registrar o número.")
                .Matches(@"^\d{6}$").WithMessage("O PIN deve ter exatamente 6 dígitos numéricos.");

            RuleFor(x => x.SolicitantePodeConectar)
                .Equal(true).WithMessage("Apenas administradores podem conectar a empresa ao WhatsApp.");
        }
    }
}
