using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;
using System;

namespace ProjetoMetaMensagem.Dominio.UseCases.Empresa.RegistraNumeroEmpresa
{
    // Refaz o POST /register do numero conectado pelo "Conectar ao WhatsApp" quando ele falhou
    // na hora (tipicamente PIN diferente do que o numero ja tinha) -- sem abrir o popup da Meta
    // de novo, ja que o code do Embedded Signup vale uma vez so.
    public class RegistraNumeroEmpresaCommand : IRequest<Response<RegistraNumeroEmpresaResult>>
    {
        public Guid EmpresaId { get; set; }
        public string? Pin { get; set; }
        public bool SolicitantePodeConectar { get; set; }
    }
}
