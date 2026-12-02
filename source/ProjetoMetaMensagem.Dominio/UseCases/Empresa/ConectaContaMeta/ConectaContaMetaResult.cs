namespace ProjetoMetaMensagem.Dominio.UseCases.Empresa.ConectaContaMeta
{
    public class ConectaContaMetaResult
    {
        public bool Sucesso { get; set; }
        public string? WabaId { get; set; }
        public string? PhoneNumberId { get; set; }
        public bool AppAssinado { get; set; }

        // false = conexao gravada, mas o numero ainda nao envia: o front oferece registrar de novo
        // (POST /api/v2/empresa/{id}/registrar-numero) com o PIN certo.
        public bool NumeroRegistrado { get; set; }
        public string? ErroRegistro { get; set; }
    }
}
