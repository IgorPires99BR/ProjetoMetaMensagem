using Dapper;
using ProjetoMetaMensagem.Dominio.Entidades;
using ProjetoMetaMensagem.Dominio.Interfaces.Repositorios;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ProjetoMetaMensagem.Data.Repositorios
{
    public class HistoricoDisparoRepository : IHistoricoDisparoRepository
    {
        private readonly DbSession _session;

        public HistoricoDisparoRepository(DbSession session)
        {
            _session = session;
        }

        public async Task Incluir(HistoricoDisparo historico)
        {
            var sql = $@"
                INSERT INTO {nameof(HistoricoDisparo)} (
                    {nameof(historico.Id)}, 
                    {nameof(historico.EmpresaId)}, 
                    {nameof(historico.ContatoId)}, 
                    {nameof(historico.TemplateId)}, 
                    {nameof(historico.TipoDisparo)}, 
                    {nameof(historico.Conteudo)}, 
                    {nameof(historico.WamidMeta)},
                    {nameof(historico.DataEnvio)},
                    {nameof(historico.MidiaId)},
                    {nameof(historico.TipoMidia)},
                    {nameof(historico.PayloadEnvio)},
                    {nameof(historico.Origem)},
                    {nameof(historico.MotivoFalha)},
                    {nameof(historico.UsuarioId)}
                )
                VALUES (
                    @{nameof(historico.Id)},
                    @{nameof(historico.EmpresaId)},
                    @{nameof(historico.ContatoId)},
                    @{nameof(historico.TemplateId)},
                    @{nameof(historico.TipoDisparo)},
                    @{nameof(historico.Conteudo)},
                    @{nameof(historico.WamidMeta)},
                    @{nameof(historico.DataEnvio)},
                    @{nameof(historico.MidiaId)},
                    @{nameof(historico.TipoMidia)},
                    @{nameof(historico.PayloadEnvio)},
                    @{nameof(historico.Origem)},
                    @{nameof(historico.MotivoFalha)},
                    @{nameof(historico.UsuarioId)}
                );";

            // Garante que a data seja preenchida caso não tenha sido setada na entidade
            if (historico.DataEnvio == default)
            {
                historico.DataEnvio = DateTime.Now;
            }

            await _session.Connection.ExecuteAsync(sql, historico, transaction: _session.Transaction);
        }

        // So template: resposta no chat ("Livre") e etapa de flow nao sao disparo para o cliente.
        // Envio que a Meta avisou ter falhado nao chegou ao contato, entao nao conta.
        public async Task<IEnumerable<UltimoDisparoContato>> ObterUltimosDisparos(Guid empresaId)
        {
            var sql = $@"
                SELECT {nameof(HistoricoDisparo.ContatoId)},
                       MAX({nameof(HistoricoDisparo.DataEnvio)}) AS {nameof(UltimoDisparoContato.DataUltimoDisparo)}
                FROM {nameof(HistoricoDisparo)}
                WHERE {nameof(HistoricoDisparo.EmpresaId)} = @EmpresaId
                  AND {nameof(HistoricoDisparo.TipoDisparo)} = 'Template'
                  AND ISNULL({nameof(HistoricoDisparo.StatusEntrega)}, '') <> 'failed'
                GROUP BY {nameof(HistoricoDisparo.ContatoId)}";

            return await _session.Connection.QueryAsync<UltimoDisparoContato>(sql,
                new { EmpresaId = empresaId }, transaction: _session.Transaction);
        }

        // So template, de proposito: e o que inicia a conversa. Resposta de flow ou de atendente nao
        // conta, senao um bot que respondeu por engano prenderia o cliente na empresa errada.
        public async Task<Guid?> ObterEmpresaDoUltimoTemplate(IEnumerable<Guid> empresas, IEnumerable<string> telefones)
        {
            var sql = @"
                SELECT TOP 1 h.EmpresaId
                FROM HistoricoDisparo h
                INNER JOIN Contato c ON c.Id = h.ContatoId
                WHERE h.EmpresaId IN @Empresas
                  AND h.TipoDisparo = 'Template'
                  AND ISNULL(h.StatusEntrega, '') <> 'failed'
                  AND (REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(c.Telefone, '+', ''), ' ', ''), '-', ''), '(', ''), ')', '') IN @Telefones
                       OR REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(c.Telefone2, '+', ''), ' ', ''), '-', ''), '(', ''), ')', '') IN @Telefones)
                ORDER BY h.DataEnvio DESC";

            return await _session.Connection.QueryFirstOrDefaultAsync<Guid?>(sql,
                new { Empresas = empresas, Telefones = telefones }, transaction: _session.Transaction);
        }

        public async Task<HistoricoDisparo?> ObterPorId(Guid id)
        {
            var sql = $@"
                SELECT * FROM {nameof(HistoricoDisparo)} 
                WHERE {nameof(HistoricoDisparo.Id)} = @{nameof(HistoricoDisparo.Id)}";

            return await _session.Connection.QueryFirstOrDefaultAsync<HistoricoDisparo>(
                sql, new { Id = id }, transaction: _session.Transaction);
        }

        public async Task<IEnumerable<HistoricoDisparo>> ListarPorContato(Guid empresaId, Guid contatoId)
        {
            var sql = $@"
        SELECT * FROM {nameof(HistoricoDisparo)} 
        WHERE {nameof(HistoricoDisparo.EmpresaId)} = @EmpresaId 
          AND {nameof(HistoricoDisparo.ContatoId)} = @ContatoId
        ORDER BY {nameof(HistoricoDisparo.DataEnvio)} ASC";

            return await _session.Connection.QueryAsync<HistoricoDisparo>(
                sql,
                new { EmpresaId = empresaId, ContatoId = contatoId },
                transaction: _session.Transaction
            );
        }

        public async Task<IEnumerable<HistoricoDisparo>> ListarPorContatoPaginado(Guid empresaId, Guid contatoId, int pagina, int tamanhoPagina)
        {
            var sql = $@"
        SELECT * FROM {nameof(HistoricoDisparo)}
        WHERE {nameof(HistoricoDisparo.EmpresaId)} = @EmpresaId AND {nameof(HistoricoDisparo.ContatoId)} = @ContatoId
        ORDER BY {nameof(HistoricoDisparo.DataEnvio)} DESC
        OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY";

            return await _session.Connection.QueryAsync<HistoricoDisparo>(
                sql,
                new { EmpresaId = empresaId, ContatoId = contatoId, Skip = pagina * tamanhoPagina, Take = tamanhoPagina },
                transaction: _session.Transaction
            );
        }

        public async Task<IEnumerable<HistoricoDisparoComTelefone>> ListarPorEmpresa(Guid empresaId)
        {
            var sql = $@"
        SELECT h.*, c.Telefone AS TelefoneContato
        FROM {nameof(HistoricoDisparo)} h
        LEFT JOIN Contato c ON c.Id = h.{nameof(HistoricoDisparo.ContatoId)}
        WHERE h.{nameof(HistoricoDisparo.EmpresaId)} = @EmpresaId
        ORDER BY h.{nameof(HistoricoDisparo.DataEnvio)} ASC";

            return await _session.Connection.QueryAsync<HistoricoDisparoComTelefone>(
                sql,
                new { EmpresaId = empresaId },
                transaction: _session.Transaction
            );
        }

        public async Task<HistoricoDisparo?> ObterPorWamidMeta(string wamidMeta)
        {
            var sql = $@"
                SELECT * FROM {nameof(HistoricoDisparo)} 
                WHERE {nameof(HistoricoDisparo.WamidMeta)} = @{nameof(HistoricoDisparo.WamidMeta)}";

            return await _session.Connection.QueryFirstOrDefaultAsync<HistoricoDisparo>(
                sql, new { WamidMeta = wamidMeta }, transaction: _session.Transaction);
        }

        public async Task<bool> ExisteMidiaId(Guid empresaId, string midiaId)
        {
            var sql = $@"
                SELECT COUNT(1) FROM {nameof(HistoricoDisparo)}
                WHERE {nameof(HistoricoDisparo.EmpresaId)} = @EmpresaId AND {nameof(HistoricoDisparo.MidiaId)} = @MidiaId";

            var count = await _session.Connection.ExecuteScalarAsync<int>(
                sql, new { EmpresaId = empresaId, MidiaId = midiaId }, transaction: _session.Transaction);
            return count > 0;
        }

        public async Task AtualizarStatusEntregaPorWamid(string wamid, string status, string? motivoFalha = null)
        {
            // COALESCE porque sent/delivered/read chegam sem bloco de erro: sem ele, qualquer
            // status posterior ao "failed" gravava NULL por cima e apagava o motivo. A Meta
            // entrega os webhooks de status fora de ordem e repetidos, entao isso acontece.
            var sql = $@"
                UPDATE {nameof(HistoricoDisparo)}
                SET {nameof(HistoricoDisparo.StatusEntrega)} = @Status,
                    {nameof(HistoricoDisparo.MotivoFalha)} = COALESCE(@MotivoFalha, {nameof(HistoricoDisparo.MotivoFalha)})
                WHERE {nameof(HistoricoDisparo.WamidMeta)} = @Wamid";

            await _session.Connection.ExecuteAsync(
                sql, new { Wamid = wamid, Status = status, MotivoFalha = motivoFalha }, transaction: _session.Transaction);
        }

    }
}

