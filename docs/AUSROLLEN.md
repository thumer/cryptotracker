# Ausrollen

Aufbau wie in der Buchhaltung: Azure App Service (Linux) im gemeinsamen Plan, Azure SQL (Basic), Key Vault, E-Mail über Azure Communication Services, Application Insights. Alles meldet sich über Managed Identities an; es gibt keine Kennwörter. Die Daten samt Originaldateien und Nachweisen liegen in der Datenbank, ein Speicherkonto gibt es nicht.

- `infra/main.bicep` beschreibt alles. Geändert wird es nur dort, nie im Portal.
- **Jeder Merge auf `main` rollt aus** (`deploy-app.yml`): bauen, testen, bei Änderungen unter `infra/` zuerst die Infrastruktur, dann die Datenbank über `CryptoTracker.DbMigrator`, dann die Anwendung. Reine Dokumentation löst nichts aus.
- Jeder Pull Request wird gebaut und getestet (`pr-build.yml`), auch gegen einen echten SQL Server.
- Migrationen müssen zur laufenden Version passen: zuerst erweitern, erst später entfernen.
- Dieses Repository ist öffentlich. Auch die Protokolle der Workflows kann jeder lesen. Abonnement, Mandant, Identität und E-Mail-Adresse stehen deshalb als Geheimnisse in der GitHub-Umgebung; GitHub schwärzt sie im Protokoll.

## Einmal einrichten

Alles in PowerShell, angemeldet mit `az login` und `gh auth login`. Die Namen in `infra/main.bicepparam` müssen dazu passen.

1. **Ressourcengruppe und Identität für das Ausrollen.** Sie darf nur in ihrer eigenen Gruppe etwas ändern und den gemeinsamen Plan mitbenutzen.

   ```powershell
   $rg = 'rg-humer-cryptotracker'; $name = 'humer-cryptotracker-deployer'
   az group create --name $rg --location westeurope
   az identity create --resource-group $rg --name $name
   $id = az identity show --resource-group $rg --name $name | ConvertFrom-Json
   $gruppe = az group show --name $rg --query id -o tsv
   $plan = az appservice plan show --resource-group rg-shared --name ASP-P0V3-default --query id -o tsv
   az role assignment create --assignee-object-id $id.principalId --assignee-principal-type ServicePrincipal --role 'Contributor' --scope $gruppe
   az role assignment create --assignee-object-id $id.principalId --assignee-principal-type ServicePrincipal --role 'Role Based Access Control Administrator' --scope $gruppe
   az role assignment create --assignee-object-id $id.principalId --assignee-principal-type ServicePrincipal --role 'Web Plan Contributor' --scope $plan
   az identity federated-credential create --resource-group $rg --identity-name $name --name github-production --issuer https://token.actions.githubusercontent.com --subject 'repo:thumer/cryptotracker:environment:production' --audiences api://AzureADTokenExchange
   ```

2. **GitHub-Umgebung `production`**, nur für den Zweig `main`, mit den Geheimnissen `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `DEPLOYER_PRINCIPAL_ID`, `INITIAL_ADMIN_EMAIL` und den Variablen `AZURE_RESOURCE_GROUP`, `DEPLOYER_NAME`. Die Variable `CUSTOM_DOMAIN` kommt erst nach Schritt 4.

3. **Pull Request auf `main` übernehmen.** Der Workflow legt alles an. Danach läuft die Anwendung unter `https://humer-cryptotracker.azurewebsites.net`.

4. **Domäne.** Beim Anbieter der Domäne zwei Einträge anlegen:

   | Art | Name | Wert |
   |---|---|---|
   | CNAME | `cryptotracker` | `humer-cryptotracker.azurewebsites.net` |
   | TXT | `asuid.cryptotracker` | Ausgabe von `az webapp show -g rg-humer-cryptotracker -n humer-cryptotracker --query customDomainVerificationId -o tsv` |

   Sobald sie gelten, binden; das Zertifikat ist kostenlos und erneuert sich selbst:

   ```powershell
   $rg = 'rg-humer-cryptotracker'; $app = 'humer-cryptotracker'; $domain = '<Domäne>'
   az webapp config hostname add -g $rg --webapp-name $app --hostname $domain
   az webapp config ssl create -g $rg --name $app --hostname $domain
   $finger = az webapp config ssl list -g $rg --query "[?subjectName=='$domain'].thumbprint" -o tsv
   az webapp config ssl bind -g $rg --name $app --certificate-thumbprint $finger --ssl-type SNI
   ```

   Danach die Variable `CUSTOM_DOMAIN` setzen und „Deploy infrastructure“ starten. Links in E-Mails, Passkeys und die Adresse für die NAS richten sich danach. **Passkeys gelten nur für die Domäne, unter der sie angelegt wurden**, also erst jetzt anlegen.

5. **Erste Anmeldung.** Der Zugang zu `INITIAL_ADMIN_EMAIL` entsteht beim Start. Auf der Anmeldeseite „Passwort vergessen“ wählen, Passwort festlegen, Authenticator-App einrichten, Wiederherstellungscodes aufheben.

6. **Daten übernehmen**, siehe [Daten einspielen](SICHERUNG.md#daten-einspielen), und die [Sicherung einrichten](SICHERUNG.md#einrichten).

## Wenn etwas nicht stimmt

- `https://<Adresse>/api/health` zeigt Zustand, Datenbank und Version. Ist die Anwendung eine Viertelstunde lang nicht gesund, kommt eine E-Mail.
- Das Protokoll: `az webapp log tail -g rg-humer-cryptotracker -n humer-cryptotracker`.
- Zugänge, Passwörter und Passkeys sind nicht in der Sicherung. Sie stehen in der Datenbank, die Azure sieben Tage lang auf jeden Zeitpunkt zurücksetzen kann.
