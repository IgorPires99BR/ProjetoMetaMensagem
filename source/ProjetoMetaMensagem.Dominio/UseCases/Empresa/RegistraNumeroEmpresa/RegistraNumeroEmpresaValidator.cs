using FluentValidation;

namespace ProjetoMetaMensagem.Dominio.UseCases.Empresa.RegistraNumeroEmpresa
{
    public class RegistraNumeroEmpresaValidator : AbstractValidator<RegistraNumeroEmpresaCommand>
    {
        public RegistraNumeroEmpresaValidator()
        {
            RuleFor(x => x.EmpresaId)
                .NotEmpty().WithMessage("Não foi possível identificar a empresa.");

            RuleFor(x => x.Pin)
                .NotEmpty().WithMessage("Informe o PIN de 6 dígitos para registrar o número.")
                .Matches(@"^\d{6}$").WithMessage("O PIN deve ter exatamente 6 dígitos numéricos.");

            RuleFor(x => x.SolicitantePodeConectar)
                .Equal(true).WithMessage("Apenas administradores podem registrar o número da empresa.");
        }
    }
}
