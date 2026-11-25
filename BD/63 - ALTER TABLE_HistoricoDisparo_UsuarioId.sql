USE ContactSolutionDB;
GO

-- Quem disparou: o relatorio de mensagens mostra o usuario nos envios do Disparador e do Chat
-- manual. Nulo nos envios automaticos (agendamento, flow, gatilho), que aparecem como SISTEMA,
-- e no historico gravado antes desta coluna. Sem FK de proposito: excluir um usuario nao pode
-- esbarrar no historico de mensagens dele.
IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[HistoricoDisparo]') AND name = 'UsuarioId')
    ALTER TABLE HistoricoDisparo ADD UsuarioId UNIQUEIDENTIFIER NULL;
GO

-- O disparo em massa sai pelo DisparoLoteWorker, fora do request: o usuario fica no lote.
IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[DisparoLote]') AND name = 'UsuarioId')
    ALTER TABLE DisparoLote ADD UsuarioId UNIQUEIDENTIFIER NULL;
GO
