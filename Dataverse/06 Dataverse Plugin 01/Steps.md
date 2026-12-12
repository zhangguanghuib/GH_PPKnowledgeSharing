1. create me a dotnet framework project so I could build my dataverse plugins. Use .net fw that is installed on this computer
2. Ok, now deploy this project into the dataverse environment https://your-org.crm.dynamics.com/ and create an sdk steps.
   After deployment create a script for future deployments.
3. .\Deploy-Plugins.ps1 -EnvironmentUrl 'https://your-org.crm.dynamics.com/' -TenantId '<your-tenant-id>'
