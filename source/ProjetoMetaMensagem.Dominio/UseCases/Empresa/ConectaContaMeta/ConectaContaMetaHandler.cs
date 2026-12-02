using Microsoft.Extensions.Logging;
using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Help.Error;
using ProjetoMetaMensagem.Dominio.Interfaces;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;
using ProjetoMetaMensagem.Dominio.Interfaces.Servicos;
using ProjetoMetaMensagem.Dominio.UseCases.Numero.Common;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Dominio.UseCases.Empresa.ConectaContaMeta
{
    public class ConectaContaMetaHandler : IRequestHandler<ConectaContaMetaCommand, Response<ConectaContaMetaResult>>
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMetaService _metaService;
        private readonly ICredenciaisMetaDaPlataforma _credenciaisMetaDaPlataforma;
        private readonly ILogger<ConectaContaMetaHandler> _logger;

        public ConectaContaMetaHandler(IUnitOfWork unitOfWork, IMetaService metaService,
            ICredenciaisMetaDaPlataforma credenciaisMetaDaPlataforma, ILogger<ConectaContaMetaHandler> logger)
        {
            _unitOfWork = unitOfWork;
            _metaService = metaService;
            _credenciaisMetaDaPlataforma = credenciaisMetaDaPlataforma;
            _logger = logger;
        }

        public async Task<Response<ConectaContaMetaResult>> Handle(ConectaContaMetaCommand command)
        {
            var response = new Response<ConectaContaMetaResult>();

            var validator = new ConectaContaMetaValidator();
            var validateResult = validator.Validate(command);
            if (!validateResult.IsValid)
            {
                response.AddErros(validateResult.Errors.ToCustomValidationFailure());
                return response;
            }

            // Rollback() do UnitOfWork estoura sem transacao aberta, e boa parte do que pode falhar
            // aqui (troca do code na Meta) acontece antes dela -- o estouro esconderia o erro real.
            var transacaoAberta = false;
            try
            {
                var empresa = await _unitOfWork.Empresa.ObterPorId(command.EmpresaId);
                if (empresa == null)
                {
                    response.AddErro("Empresa não encontrada.");
                    return response;
                }

                // O token que sai do "code" ja e o de usuario de sistema de integracao do negocio
                // (o fluxo de Tech Provider da Meta usa ele direto). Nao passa pelo
                // fb_exchange_token: aquilo e para token de usuario, e trocar poderia devolver um
                // token de 60 dias -- a empresa desconectaria sozinha sem nada para renovar.
                var accessToken = await _metaService.TrocarCodeEmbeddedSignupAsync(command.Code);
                if (string.IsNullOrEmpty(accessToken))
                {
                    response.AddErro("A Meta aceitou a requisição, mas não retornou um token de sistema válido.");
                    return response;
                }

                var phoneNumberId = await EmbeddedSignupMeta.ResolverPhoneNumberIdAsync(
                    _metaService, command.PhoneNumberId, command.WabaId, accessToken, _logger);
                if (string.IsNullOrEmpty(phoneNumberId))
                {
                    response.AddErro("Não foi possível identificar qual número foi conectado na Meta. Tente conectar novamente escolhendo um único número.");
                    return response;
                }

                // Quem tem acesso ao Business da Contact Solution ve o numero da plataforma no popup.
                // Escolher ele registraria o numero que atende todas as empresas com o PIN deste
                // cliente e ainda o tiraria das outras empresas que o compartilham.
                var wabaDaPlataforma = await _credenciaisMetaDaPlataforma.ObterWabaIdDaPlataforma();
                var outrasEmpresasNoNumero = (await _unitOfWork.Empresa.ObterTodasPorPhoneNumberId(phoneNumberId))
                    .Where(id => id != command.EmpresaId);
                if ((!string.IsNullOrEmpty(command.WabaId) && string.Equals(command.WabaId, wabaDaPlataforma, StringComparison.Ordinal)) || outrasEmpresasNoNumero.Any())
                {
                    response.AddErro("O número escolhido já pertence a outra conta da Contact Solution. Conecte o número próprio da empresa.");
                    return response;
                }

                _unitOfWork.BeginTransaction();
                transacaoAberta = true;
                await _unitOfWork.Empresa.AtualizarCredenciaisMeta(
                    command.EmpresaId, command.WabaId, phoneNumberId, accessToken);
                _unitOfWork.Commit();
                transacaoAberta = false;

                // Daqui pra baixo e efeito colateral na Meta, nao no nosso banco: uma falha nao
                // desfaz a conexao ja gravada, so fica pendente de nova tentativa.
                var appAssinado = !string.IsNullOrEmpty(command.WabaId)
                    && await _metaService.AssinarAppNoWabaAsync(command.WabaId, accessToken);
                if (!appAssinado)
                {
                    _logger.LogWarning("Falha ao assinar o app no WABA {WabaId} apos conectar a Empresa {EmpresaId}. A empresa ficara sem receber mensagens ate uma sincronizacao bem sucedida.", command.WabaId, command.EmpresaId);
                }

                var (registrado, erroRegistro) = await EmbeddedSignupMeta.RegistrarAsync(
                    _metaService, phoneNumberId, accessToken, command.Pin!, _logger);

                response.AddValue(new ConectaContaMetaResult
                {
                    Sucesso = true,
                    WabaId = command.WabaId,
                    PhoneNumberId = phoneNumberId,
                    AppAssinado = appAssinado,
                    NumeroRegistrado = registrado,
                    ErroRegistro = erroRegistro
                });
            }
            catch (Exception ex)
            {
                if (transacaoAberta) _unitOfWork.Rollback();
                response.AddErroServico(ex, _logger, nameof(ConectaContaMetaHandler));
            }

            return response;
        }
    }
}
