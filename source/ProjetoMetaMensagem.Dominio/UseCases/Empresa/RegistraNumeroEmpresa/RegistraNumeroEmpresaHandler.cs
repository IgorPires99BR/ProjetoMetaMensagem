using Microsoft.Extensions.Logging;
using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Help.Error;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Dominio.UseCases.Empresa.RegistraNumeroEmpresa
{
    public class RegistraNumeroEmpresaHandler : IRequestHandler<RegistraNumeroEmpresaCommand, Response<RegistraNumeroEmpresaResult>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMetaService _metaService;
        private readonly ICredenciaisMetaDaPlataforma _credenciaisMetaDaPlataforma;
        private readonly ILogger<RegistraNumeroEmpresaHandler> _logger;

        public RegistraNumeroEmpresaHandler(IUnitOfWork unitOfWork, IMetaService metaService,
            ICredenciaisMetaDaPlataforma credenciaisMetaDaPlataforma, ILogger<RegistraNumeroEmpresaHandler> logger)
        {
            _unitOfWork = unitOfWork;
            _metaService = metaService;
            _credenciaisMetaDaPlataforma = credenciaisMetaDaPlataforma;
            _logger = logger;
        }

        public async Task<Response<RegistraNumeroEmpresaResult>> Handle(RegistraNumeroEmpresaCommand command)
        {
            var response = new Response<RegistraNumeroEmpresaResult>();

            var validateResult = new RegistraNumeroEmpresaValidator().Validate(command);
            if (!validateResult.IsValid)
            {
                response.AddErros(validateResult.Errors.ToCustomValidationFailure());
                return response;
            }

            try
            {
                var empresa = await _unitOfWork.Empresa.ObterPorId(command.EmpresaId);
                if (empresa == null)
                {
                    response.AddErro("Empresa não encontrada.");
                    return response;
                }

                if (string.IsNullOrEmpty(empresa.PhoneNumberId) || string.IsNullOrEmpty(empresa.MetaAccessToken))
                {
                    response.AddErro("Esta empresa ainda não está conectada ao WhatsApp. Use \"Conectar ao WhatsApp\" primeiro.");
                    return response;
                }

                // Empresa sem conta propria dispara pelo numero da Contact Solution (credenciais
                // copiadas). Registrar aqui trocaria o PIN do numero da plataforma, que atende
                // todas as empresas que o compartilham.
                var wabaDaPlataforma = await _credenciaisMetaDaPlataforma.ObterWabaIdDaPlataforma();
                var empresasNoNumero = await _unitOfWork.Empresa.ObterTodasPorPhoneNumberId(empresa.PhoneNumberId);
                if ((!string.IsNullOrEmpty(empresa.WabaId) && string.Equals(empresa.WabaId, wabaDaPlataforma, StringComparison.Ordinal)) || empresasNoNumero.Count > 1)
                {
                    response.AddErro("Esta empresa usa o número compartilhado da Contact Solution, que não pode ser registrado por aqui.");
                    return response;
                }

                await _metaService.RegistrarNumeroAsync(empresa.PhoneNumberId, empresa.MetaAccessToken, command.Pin!);

                response.AddValue(new RegistraNumeroEmpresaResult { PhoneNumberId = empresa.PhoneNumberId });
            }
            catch (Exception ex)
            {
                response.AddErroServico(ex, _logger, nameof(RegistraNumeroEmpresaHandler));
            }

            return response;
        }
    }
}
