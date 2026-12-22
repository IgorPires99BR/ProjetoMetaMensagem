using ProjetoMetaMensagem.Dominio.Help.Error;
using Microsoft.AspNetCore.Mvc;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.AlteraEmpresa;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.AtualizaWabaId;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.ConectaContaMeta;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.RegistraNumeroEmpresa;
using ProjetoMetaMensagem.WebAPI.Controllers.Numero;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.CriaContaCliente;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.CriaEmpresa;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.CriaSubcontaAsaas;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.VinculaSubcontaAsaas;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.DeletaEmpresa;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.ObtemDadosBancarios;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.ObtemEmpresa;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.ObtemSituacaoSubconta;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.DesconectaMercadoPago;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.IniciaConexaoMercadoPago;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.ObtemProvedorCobranca;
using ProjetoMetaMensagem.Dominio.UseCases.Empresa.SalvaDadosBancarios;
using ProjetoMetaMensagem.WebAPI.Common;
using System.Net;

namespace ProjetoMetaMensagem.WebAPI.Controllers.Empresa
{
    [ApiController]
    public class EmpresasController : Controller
    {
        private readonly IMediator _mediator;

        private readonly ILogger<EmpresasController> _logger;

        public EmpresasController(IMediator mediator, ILogger<EmpresasController> logger)
        {
            _mediator = mediator;
            _logger = logger;
        }

        [HttpPost("api/v2/empresa/criar-conta-cliente")]
        public async Task<IActionResult> CriarContaCliente([FromBody] CriaContaClienteCommand command)
        {
            try
            {
                // Do token, nunca do corpo: senao qualquer admin de qualquer empresa cliente
                // se declararia conta de operacao e criaria tenants novos.
                command.SolicitanteEhAdminDaPlataforma = this.EhAdminDaPlataforma();

                var resultado = await _mediator.Send(command);
                return this.ValidateResponse(resultado != null ? (int)HttpStatusCode.Created : (int)HttpStatusCode.BadRequest, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.CriarContaCliente"), tipo = "Servico" });
            }
        }

        [HttpPost("api/v2/empresa/incluir")]
        public async Task<IActionResult> Incluir([FromBody] CriaEmpresaCommand command)
        {
            try
            {
                var resultado = await _mediator.Send(command);
                return this.ValidateResponse(resultado != null ? (int)HttpStatusCode.Created : (int)HttpStatusCode.BadRequest, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.Incluir"), tipo = "Servico" });
            }
        }

        [HttpPut("api/v2/empresa/alterar")]
        public async Task<IActionResult> Alterar([FromBody] AlteraEmpresaCommand command)
        {
            try
            {
                var resultado = await _mediator.Send(command);
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.Alterar"), tipo = "Servico" });
            }
        }

        [HttpDelete("api/v2/empresa/excluir/{id}")]
        public async Task<IActionResult> Excluir(string id)
        {
            try
            {
                var resultado = await _mediator.Send(new DeletaEmpresaCommand { IdEmpresa = id });
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.Excluir"), tipo = "Servico" });
            }
        }

        //[HttpGet("api/empresa/obter-por-id/{id}")]
        //public async Task<IActionResult> ObterPorId(string id)
        //{
        //    var resultado = await _mediator.Send(new ObterEmpresaPorIdQuery { Id = id });
        //    return this.ValidateResponse(resultado != null ? (int)HttpStatusCode.OK : (int)HttpStatusCode.NotFound, resultado);
        //}

        [HttpGet("api/v2/empresa/obter")]
        public async Task<IActionResult> Obter()
        {
            try
            {
                // Escopo vem do token, nunca do cliente.
                var claimEmpresa = User.FindFirst("empresaId")?.Value;
                // Listar TODAS as empresas (com o MetaAccessToken de cada uma) e privilegio de
                // plataforma. O admin do cliente abre a mesma tela, mas so com a empresa dele.
                var comando = new ObtemEmpresaCommand
                {
                    SolicitanteEhAdmin = this.EhAdminDaPlataforma(),
                    EmpresaIdSolicitante = Guid.TryParse(claimEmpresa, out var idEmpresa) ? idEmpresa : null
                };

                var resultado = await _mediator.Send(comando);
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.Obter"), tipo = "Servico" });
            }
        }

        // Embedded Signup a nivel de Empresa ("Conectar ao WhatsApp"): da a ela WABA e numero
        // proprios em vez do numero compartilhado da Contact Solution. Conta de plataforma ou o
        // admin da propria empresa -- quem pagou o plano conecta sozinho. O EmpresaAccessFilter
        // barra o admin do cliente que mandar a EmpresaId de outra empresa no corpo.
        [HttpPost("api/v2/empresa/conectar-meta")]
        public async Task<IActionResult> ConectarMeta([FromBody] ConectaContaMetaCommand command)
        {
            try
            {
                command.SolicitantePodeConectar = this.EhAdminDaPlataforma() || this.EhAdmin();
                if (!command.SolicitantePodeConectar)
                {
                    return StatusCode(403, new { mensagem = "Apenas administradores podem conectar a empresa ao WhatsApp.", tipo = "Negocio" });
                }

                var resultado = await _mediator.Send(command);
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.ConectarMeta"), tipo = "Servico" });
            }
        }

        [HttpPost("api/v2/empresa/{empresaId}/registrar-numero")]
        public async Task<IActionResult> RegistrarNumero([FromRoute] Guid empresaId, [FromBody] AtivaCoexistenciaRequestBody body)
        {
            try
            {
                // Corpo so com o PIN: o EmpresaAccessFilter confere a empresa pela rota.
                var command = new RegistraNumeroEmpresaCommand
                {
                    EmpresaId = empresaId,
                    Pin = body?.Pin,
                    SolicitantePodeConectar = this.EhAdminDaPlataforma() || this.EhAdmin()
                };
                if (!command.SolicitantePodeConectar)
                {
                    return StatusCode(403, new { mensagem = "Apenas administradores podem registrar o número da empresa.", tipo = "Negocio" });
                }

                var resultado = await _mediator.Send(command);
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.RegistrarNumero"), tipo = "Servico" });
            }
        }

        // Subconta Asaas onde a empresa recebe o repasse das cobrancas aos clientes dela. So admin: a
        // tela de Empresas ja e restrita a admin no front, mas o endpoint nao pode depender disso
        // -- um vendedor nao tem por que ver nem trocar a conta que recebe o dinheiro. O recorte
        // por empresa (empresaId na rota/corpo) fica com o EmpresaAccessFilter.
        [HttpGet("api/v2/empresa/{empresaId}/dados-bancarios")]
        public async Task<IActionResult> ObterDadosBancarios([FromRoute] Guid empresaId)
        {
            try
            {
                if (!this.EhAdmin() && !this.EhAdminDaPlataforma())
                    return StatusCode(403, new { mensagem = "Apenas administradores podem ver os dados bancários da empresa.", tipo = "Negocio" });

                var resultado = await _mediator.Send(new ObtemDadosBancariosCommand(empresaId));
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.ObterDadosBancarios"), tipo = "Servico" });
            }
        }

        // Situacao cadastral e documentos pendentes da subconta no Asaas: sem aprovacao, o repasse
        // cai na subconta mas nao pode ser sacado.
        [HttpGet("api/v2/empresa/{empresaId}/dados-bancarios/situacao-subconta")]
        public async Task<IActionResult> ObterSituacaoSubconta([FromRoute] Guid empresaId)
        {
            try
            {
                if (!this.EhAdmin() && !this.EhAdminDaPlataforma())
                    return StatusCode(403, new { mensagem = "Apenas administradores podem ver os dados bancários da empresa.", tipo = "Negocio" });

                var resultado = await _mediator.Send(new ObtemSituacaoSubcontaCommand(empresaId));
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.ObterSituacaoSubconta"), tipo = "Servico" });
            }
        }

        [HttpPut("api/v2/empresa/dados-bancarios")]
        public async Task<IActionResult> SalvarDadosBancarios([FromBody] SalvaDadosBancariosCommand command)
        {
            try
            {
                if (!this.EhAdmin() && !this.EhAdminDaPlataforma())
                    return StatusCode(403, new { mensagem = "Apenas administradores podem alterar os dados bancários da empresa.", tipo = "Negocio" });

                // Do token, nunca do corpo: so o admin da plataforma define a comissao.
                command.SolicitanteEhAdminDaPlataforma = this.EhAdminDaPlataforma();

                var resultado = await _mediator.Send(command);
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.SalvarDadosBancarios"), tipo = "Servico" });
            }
        }

        // Abre a subconta Asaas que recebe o repasse. Mesma regra de acesso dos dados bancarios:
        // e a propria empresa (o admin dela) quem fornece os dados cadastrais.
        [HttpPost("api/v2/empresa/dados-bancarios/subconta-asaas")]
        public async Task<IActionResult> CriarSubcontaAsaas([FromBody] CriaSubcontaAsaasCommand command)
        {
            try
            {
                if (!this.EhAdmin() && !this.EhAdminDaPlataforma())
                    return StatusCode(403, new { mensagem = "Apenas administradores podem criar a subconta da empresa.", tipo = "Negocio" });

                // Do token, nunca do corpo: so o admin da plataforma troca a conta propria pela subconta.
                command.SolicitanteEhAdminDaPlataforma = this.EhAdminDaPlataforma();

                var resultado = await _mediator.Send(command);
                return this.ValidateResponse((int)HttpStatusCode.Created, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.CriarSubcontaAsaas"), tipo = "Servico" });
            }
        }

        // Liga uma subconta aberta pelo painel do Asaas. So admin da plataforma: o admin da empresa
        // poderia colar o walletId de OUTRA empresa (toda subconta e da mesma conta da plataforma)
        // e desviar o repasse dela.
        [HttpPost("api/v2/empresa/dados-bancarios/vincular-subconta-asaas")]
        public async Task<IActionResult> VincularSubcontaAsaas([FromBody] VinculaSubcontaAsaasCommand command)
        {
            try
            {
                if (!this.EhAdminDaPlataforma())
                    return StatusCode(403, new { mensagem = "Apenas a conta de plataforma pode vincular uma subconta existente.", tipo = "Negocio" });

                var resultado = await _mediator.Send(command);
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.VincularSubcontaAsaas"), tipo = "Servico" });
            }
        }

        // Inicio da conexao da conta Mercado Pago da empresa (OAuth). Mesma regra da subconta Asaas:
        // e o admin da propria empresa quem autoriza, com a conta dele no Mercado Pago. O retorno
        // chega em MercadoPagoOAuthController.
        [HttpPost("api/v2/empresa/{empresaId}/dados-bancarios/mercadopago/conectar")]
        public async Task<IActionResult> ConectarMercadoPago([FromRoute] Guid empresaId)
        {
            try
            {
                if (!this.EhAdmin() && !this.EhAdminDaPlataforma())
                    return StatusCode(403, new { mensagem = "Apenas administradores podem conectar a conta de recebimento da empresa.", tipo = "Negocio" });

                var resultado = await _mediator.Send(new IniciaConexaoMercadoPagoCommand { EmpresaId = empresaId });
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.ConectarMercadoPago"), tipo = "Servico" });
            }
        }

        [HttpDelete("api/v2/empresa/{empresaId}/dados-bancarios/mercadopago")]
        public async Task<IActionResult> DesconectarMercadoPago([FromRoute] Guid empresaId)
        {
            try
            {
                if (!this.EhAdmin() && !this.EhAdminDaPlataforma())
                    return StatusCode(403, new { mensagem = "Apenas administradores podem desconectar a conta de recebimento da empresa.", tipo = "Negocio" });

                var resultado = await _mediator.Send(new DesconectaMercadoPagoCommand { EmpresaId = empresaId });
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.DesconectarMercadoPago"), tipo = "Servico" });
            }
        }

        // Adquirente das cobrancas da empresa, para as telas de disparo. Qualquer usuario da
        // empresa (o recorte por empresa fica com o EmpresaAccessFilter): so nomes, nada sensivel.
        [HttpGet("api/v2/empresa/{empresaId}/provedor-cobranca")]
        public async Task<IActionResult> ObterProvedorCobranca([FromRoute] Guid empresaId)
        {
            try
            {
                var resultado = await _mediator.Send(new ObtemProvedorCobrancaCommand(empresaId));
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.ObterProvedorCobranca"), tipo = "Servico" });
            }
        }

        [HttpPost("api/v2/empresa/atualizar-waba/{empresaId}")]
        public async Task<IActionResult> AtualizarWabaId([FromRoute] Guid empresaId, [FromBody]string accessToken)
        {
            try
            {
                var resultado = await _mediator.Send(new AtualizaWabaIdCommand(empresaId,accessToken));
                return this.ValidateResponse((int)HttpStatusCode.OK, resultado);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensagem = TratamentoErro.Tratar(ex, _logger, "EmpresasController.AtualizarWabaId"), tipo = "Servico" });
            }
        }
    }
}
