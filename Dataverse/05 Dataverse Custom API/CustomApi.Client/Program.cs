using System;
using System.ServiceModel;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;

namespace DataverseCustomApi
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 1 && (args[0] == "--help" || args[0] == "-h"))
            {
                PrintUsage();
                return 0;
            }

            bool create = args.Length == 3 && args[0] == "create";
            bool invoke = args.Length == 2 && args[0] == "invoke";
            Guid pluginTypeId = Guid.Empty;
            if ((!create && !invoke)
                || (create && (!Guid.TryParse(args[1], out pluginTypeId)
                    || pluginTypeId == Guid.Empty || string.IsNullOrWhiteSpace(args[2])))
                || (invoke && string.IsNullOrWhiteSpace(args[1])))
            {
                Console.Error.WriteLine("Invalid command or arguments.");
                PrintUsage();
                return 2;
            }

            string? connectionString = Environment.GetEnvironmentVariable("DATAVERSE_CONNECTION_STRING");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                Console.Error.WriteLine("Set DATAVERSE_CONNECTION_STRING before connecting to Dataverse.");
                return 2;
            }

            try
            {
                using (var client = new ServiceClient(connectionString))
                {
                    if (!client.IsReady)
                        throw new InvalidOperationException(
                            "Dataverse connection failed. Check your connection settings and authentication.");

                    var api = new CustomApiOperations(client);
                    if (create)
                    {
                        Guid id = api.Create(pluginTypeId, args[2]);
                        Console.WriteLine($"Created {ApiContract.MessageName}: {id}");
                    }
                    else
                    {
                        Console.WriteLine(api.Invoke(args[1]));
                    }
                }
                return 0;
            }
            catch (FaultException<OrganizationServiceFault> ex)
            {
                Console.Error.WriteLine($"Dataverse error ({ex.Detail.ErrorCode}): {ex.Detail.Message}");
                return 1;
            }
            catch (InvalidOperationException ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("CustomApi.Client create <plug-in-type-guid> <solution-unique-name>");
            Console.WriteLine("CustomApi.Client invoke <name>");
            Console.WriteLine("Connection: DATAVERSE_CONNECTION_STRING environment variable.");
            Console.WriteLine("create writes API metadata; invoke executes the registered API.");
        }
    }
}
