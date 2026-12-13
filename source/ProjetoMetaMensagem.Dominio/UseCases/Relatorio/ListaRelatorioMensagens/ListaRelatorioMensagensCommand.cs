using ProjetoMetaMensagem.Dominio.Common;
using ProjetoMetaMensagem.Dominio.Interfaces.Mediator;
using System;

namespace ProjetoMetaMensagem.Dominio.UseCases.Relatorio.ListaRelatorioMensagens
{
    public class ListaRelatorioMensagensCommand : IRequest<Response<ListaRelatorioMensagensResult>>
    {
        // Escopo sempre vindo do token: a rota antiga aceitava qualquer empresaId e mostrava o
        // historico de outra empresa. Nulo so pra admin da plataforma (ve todas).
        public Guid? EmpresaIdSolicitante { get; set; }
        public DateTime? DataInicio { get; set; }
        public DateTime? DataFim { get; set; }

        // Ver SituacaoRelatorioMensagem. Nulo = todas.
        public string? Situacao { get; set; }
        public int Pagina { get; set; } = 0;
        public int TamanhoPagina { get; set; } = 50;
    }
}
