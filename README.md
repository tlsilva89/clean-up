# Clean Up Service

Servico .NET 10 para Linux que executa uma limpeza no boot pelo `systemd` e grava logs na pasta de publicacao, em `logs/cleanup-yyyyMMdd.log`.

## O que ele limpa

Os alvos ficam em `CleanUpService/appsettings.json`.

Por padrao:

- `/tmp`: arquivos e diretorios vazios com mais de 7 dias.
- `/var/tmp`: arquivos e diretorios vazios com mais de 30 dias.
- `logs/*.log`: logs do proprio servico com mais de 30 dias.

O servico ignora links simbolicos, ignora caminhos raiz protegidos e registra as falhas sem interromper toda a execucao.

## Publicar

Publicacao self-contained para Linux x64:

```bash
dotnet publish CleanUpService/CleanUpService.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o ./publish
```

Copie a pasta publicada para `/opt/clean-up`:

```bash
sudo mkdir -p /opt/clean-up
sudo cp -r ./publish/* /opt/clean-up/
sudo chmod +x /opt/clean-up/CleanUpService
```

Se o servico nao rodar como `root`, garanta permissao de escrita na pasta de publicacao para criar `logs/`.

## Instalar no systemd

```bash
sudo cp deploy/clean-up.service /etc/systemd/system/clean-up.service
sudo systemctl daemon-reload
sudo systemctl enable clean-up.service
sudo systemctl start clean-up.service
```

Ver status:

```bash
systemctl status clean-up.service
journalctl -u clean-up.service
ls -la /opt/clean-up/logs
```

## Simular sem remover

Altere `Cleanup:DryRun` para `true` no `appsettings.json`. No ambiente de desenvolvimento, `appsettings.Development.json` ja deixa `DryRun` ativo.
