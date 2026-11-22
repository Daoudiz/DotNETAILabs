using DotNetIALabs.Configuration;
using DotNetIALabs.Presentation.Labs;
using DotNetIALabs.Presentation.Labs.PromptEngineeringLabs;
using Microsoft.Extensions.Options;

namespace DotNetIALabs.Presentation
{
    public sealed class ConsoleChatRunner(
        IOptions<AiOptions> aiOptions,
        ChatLabs chatLabs,
        VectorSearchLab vectorSearchLab,
        FunctionsCallLabs functionCallLab,
        PromptPrincipalesLabs promptPrincipalesLabs,
        ChatBotLabs chatBotLabs,
        RAGLabs rAGLabs,
        PgVectorHotelsLab pgVectorHotelsLab)
    {      

        public async Task RunAsync(CancellationToken cancellationToken )
        {
            string aiModel = string.Empty;
            string embeddingModel = string.Empty;

            switch(aiOptions.Value.Provider)
            {
                case ("Ollama"):
                    aiModel = aiOptions.Value.Providers.Ollama.Model;
                    embeddingModel = aiOptions.Value.Providers.Ollama.EmbeddingModel;
                    break;
                case ("OpenAI"):
                    aiModel = aiOptions.Value.Providers.OpenAI.Model;
                    embeddingModel = aiOptions.Value.Providers.OpenAI.EmbeddingModel;
                        break;
                case ("AzureOpenAI"):
                    aiModel = aiOptions.Value.Providers.AzureOpenAI.Deployment;
                    embeddingModel = aiOptions.Value.Providers.AzureOpenAI.EmbeddingDeployment;
                    break;
            }           
            


            Console.WriteLine($"Assistant IA {aiModel}  prêt. avec le modèl d'embedding {embeddingModel} ");                              

            while (!cancellationToken.IsCancellationRequested)
            {
                WriteMenu();

                string? choice = await Console.In.ReadLineAsync(cancellationToken);

                if (choice is null)
                {
                    return;
                }

                choice = choice.Trim();


                if (choice.Equals("exit", StringComparison.OrdinalIgnoreCase)
                || choice.Equals("quit", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Fin de l'application.");
                    return;
                }

                try
                {
                    await RunSelectedLabAsync(choice, cancellationToken);
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine();
                    Console.Error.WriteLine(
                        $"Le lab n'a pas pu être exécuté : {exception.Message}");
                    Console.Error.WriteLine();
                }
            }

        }

        private async Task RunSelectedLabAsync(
        string choice,
        CancellationToken cancellationToken)
        {
            switch (choice)
            {
                case "1":
                    await chatLabs.RunSimpleCallAsync(cancellationToken);
                    break;
                case "2":
                    await chatLabs.RunConversationAsync(cancellationToken);
                    break;
                case "3":
                    await chatLabs.RunStructuredOutputAsync(cancellationToken);
                    break;
                case "4":
                    await vectorSearchLab.RunSearchAzureServicesAsync(cancellationToken);
                    break;
                case "5":
                    await vectorSearchLab.RunSearchEquipmentRulesAsync(cancellationToken);
                    break;
                case "6":
                    await functionCallLab.RunSimpleFunctionCallAsync(cancellationToken);
                    break;
                case "7":
                    await functionCallLab.RunMultipleFunctionCallAsync(cancellationToken);
                    break;
                case "8":
                    await functionCallLab.RunSimpleDirectFunctionCall();
                    break;
                case "9":
                    await functionCallLab.RunFunctionInvokingChatClient(cancellationToken);
                    break;
                case "10":
                    await promptPrincipalesLabs.RunTactic1UsingDelimeters(cancellationToken);
                    break;
                case "11":
                    await promptPrincipalesLabs.RunTactic2AskStructredOutput(cancellationToken);
                    break;
                case "12":
                    await promptPrincipalesLabs.RunTactic3AskCheckConditions(cancellationToken);
                    break;
                case "13":
                    await promptPrincipalesLabs.RunTactic4Fewshot(cancellationToken);
                    break;
                case "14":
                    await promptPrincipalesLabs.RunTactic1SpecifySteps(cancellationToken);
                    break;
                case "15":
                    await promptPrincipalesLabs.RunTactic2InstructOwnSolution(cancellationToken);
                    break;
                case "16":
                    await promptPrincipalesLabs.RunHallucinationSample(cancellationToken);
                    break;
                case "17":
                    await promptPrincipalesLabs.RunIterativePrompt(cancellationToken);
                    break;
                case "18":
                    await promptPrincipalesLabs.RunSummarizePrompt(cancellationToken);
                    break;
                case "19":
                    await promptPrincipalesLabs.RunInferringPrompt(cancellationToken);
                    break;
                case "20":
                    await promptPrincipalesLabs.RunExpandingPrompt(cancellationToken);
                    break;
                case "21":
                    await chatBotLabs.RunUndestandRoles(cancellationToken);
                    break;
                case "22":
                    await chatBotLabs.RunSimulateRoles(cancellationToken);
                    break;
                case "23":
                    await chatBotLabs.RunOrderBot(cancellationToken);
                    break;
                case "24":
                    await chatBotLabs.RunOrderBotWithIChatClient(cancellationToken);
                    break;
                case "25":
                    await rAGLabs.RunDataIngestionPipeline(cancellationToken);
                    break;
                case "26":
                    await rAGLabs.RunPdfDataIngestionPipeline(cancellationToken);
                    break;
                case "27":
                    await RunPgVectorHotelsMenuAsync(cancellationToken);
                    break;

                default:
                    Console.WriteLine(
                        $"Choix inconnu : '{choice}'. Sélectionnez 1 à 27.");
                    break;
            }
        }

        private async Task RunPgVectorHotelsMenuAsync(
            CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                WritePgVectorHotelsMenu();

                string? choice = await Console.In.ReadLineAsync(
                    cancellationToken);

                if (choice is null)
                {
                    return;
                }

                choice = choice.Trim();

                if (choice == "0" ||
                    choice.Equals("retour", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                try
                {
                    await RunSelectedPgVectorHotelsActionAsync(
                        choice,
                        cancellationToken);
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine();
                    Console.Error.WriteLine(
                        $"L'opération a échoué : {exception.Message}");
                    Console.Error.WriteLine();
                }
            }
        }

        private async Task RunSelectedPgVectorHotelsActionAsync(
            string choice,
            CancellationToken cancellationToken)
        {
            switch (choice)
            {
                case "1":
                    await pgVectorHotelsLab.InitializeAsync(cancellationToken);
                    break;
                case "2":
                    await pgVectorHotelsLab.RunSearchAsync(cancellationToken);
                    break;
                case "3":
                    await RunHotelSearchByCityAsync(cancellationToken);
                    break;
                case "4":
                    await RunPagedHotelSearchAsync(cancellationToken);
                    break;
                case "5":
                    await DisplayHotelAsync(cancellationToken);
                    break;
                case "6":
                    await DisplayHotelsAsync(cancellationToken);
                    break;
                case "7":
                    await DeleteHotelAsync(cancellationToken);
                    break;
                case "8":
                    await DeleteHotelCollectionAsync(cancellationToken);
                    break;
                default:
                    Console.WriteLine(
                        $"Choix inconnu : '{choice}'. Sélectionnez 0 à 8.");
                    break;
            }
        }

        private async Task RunHotelSearchByCityAsync(
            CancellationToken cancellationToken)
        {
            string? city = await ReadRequiredValueAsync(
                "Ville : ",
                cancellationToken);
            if (city is null)
            {
                return;
            }

            string? query = await ReadRequiredValueAsync(
                "Description de l'hôtel recherché : ",
                cancellationToken);
            if (query is null)
            {
                return;
            }

            await pgVectorHotelsLab.SearchByCityAsync(
                city,
                query,
                cancellationToken);
        }

        private async Task RunPagedHotelSearchAsync(
            CancellationToken cancellationToken)
        {
            string? query = await ReadRequiredValueAsync(
                "Description de l'hôtel recherché : ",
                cancellationToken);
            if (query is null)
            {
                return;
            }

            int? skip = await ReadInt32Async(
                "Nombre de résultats à ignorer : ",
                minimum: 0,
                cancellationToken);
            if (skip is null)
            {
                return;
            }

            int? top = await ReadInt32Async(
                "Nombre de résultats à afficher : ",
                minimum: 1,
                cancellationToken);
            if (top is null)
            {
                return;
            }

            await pgVectorHotelsLab.RunPagedSearchAsync(
                query,
                skip.Value,
                top.Value,
                cancellationToken);
        }

        private async Task DisplayHotelAsync(
            CancellationToken cancellationToken)
        {
            long? hotelId = await ReadInt64Async(
                "Identifiant de l'hôtel : ",
                cancellationToken);
            if (hotelId is null)
            {
                return;
            }

            await pgVectorHotelsLab.DisplayHotelAsync(
                hotelId.Value,
                cancellationToken);
        }

        private async Task DisplayHotelsAsync(
            CancellationToken cancellationToken)
        {
            string? input = await ReadRequiredValueAsync(
                "Identifiants séparés par des virgules : ",
                cancellationToken);
            if (input is null)
            {
                return;
            }

            string[] values = input.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries);

            List<long> hotelIds = [];
            foreach (string value in values)
            {
                if (!long.TryParse(value, out long hotelId))
                {
                    Console.WriteLine(
                        $"L'identifiant '{value}' n'est pas valide.");
                    return;
                }

                hotelIds.Add(hotelId);
            }

            await pgVectorHotelsLab.DisplayHotelsAsync(
                hotelIds,
                cancellationToken);
        }

        private async Task DeleteHotelAsync(
            CancellationToken cancellationToken)
        {
            long? hotelId = await ReadInt64Async(
                "Identifiant de l'hôtel à supprimer : ",
                cancellationToken);
            if (hotelId is null)
            {
                return;
            }

            if (!await ConfirmAsync(
                $"Supprimer l'hôtel {hotelId.Value} ? (oui/non) : ",
                cancellationToken))
            {
                Console.WriteLine("Suppression annulée.");
                return;
            }

            await pgVectorHotelsLab.DeleteHotelAsync(
                hotelId.Value,
                cancellationToken);
        }

        private async Task DeleteHotelCollectionAsync(
            CancellationToken cancellationToken)
        {
            if (!await ConfirmAsync(
                "Supprimer toute la collection d'hôtels ? (oui/non) : ",
                cancellationToken))
            {
                Console.WriteLine("Suppression annulée.");
                return;
            }

            await pgVectorHotelsLab.DeleteCollectionAsync(cancellationToken);
        }

        private static async Task<string?> ReadRequiredValueAsync(
            string prompt,
            CancellationToken cancellationToken)
        {
            Console.Write(prompt);
            string? input = await Console.In.ReadLineAsync(cancellationToken);

            if (input is null)
            {
                return null;
            }

            input = input.Trim();
            if (input.Length == 0)
            {
                Console.WriteLine("Une valeur est obligatoire.");
                return null;
            }

            return input;
        }

        private static async Task<int?> ReadInt32Async(
            string prompt,
            int minimum,
            CancellationToken cancellationToken)
        {
            string? input = await ReadRequiredValueAsync(
                prompt,
                cancellationToken);

            if (input is null)
            {
                return null;
            }

            if (!int.TryParse(input, out int value) || value < minimum)
            {
                Console.WriteLine(
                    $"Saisissez un entier supérieur ou égal à {minimum}.");
                return null;
            }

            return value;
        }

        private static async Task<long?> ReadInt64Async(
            string prompt,
            CancellationToken cancellationToken)
        {
            string? input = await ReadRequiredValueAsync(
                prompt,
                cancellationToken);

            if (input is null)
            {
                return null;
            }

            if (!long.TryParse(input, out long value))
            {
                Console.WriteLine("Saisissez un identifiant entier valide.");
                return null;
            }

            return value;
        }

        private static async Task<bool> ConfirmAsync(
            string prompt,
            CancellationToken cancellationToken)
        {
            Console.Write(prompt);
            string? input = await Console.In.ReadLineAsync(cancellationToken);

            return input?.Trim().Equals(
                "oui",
                StringComparison.OrdinalIgnoreCase) == true;
        }

        private static void WritePgVectorHotelsMenu()
        {
            Console.WriteLine();
            Console.WriteLine("Hôtels avec PostgreSQL/pgvector :");
            Console.WriteLine("1. Initialiser ou réindexer les hôtels");
            Console.WriteLine("2. Rechercher un hôtel");
            Console.WriteLine("3. Rechercher un hôtel par ville");
            Console.WriteLine("4. Effectuer une recherche paginée");
            Console.WriteLine("5. Afficher un hôtel par identifiant");
            Console.WriteLine("6. Afficher plusieurs hôtels");
            Console.WriteLine("7. Supprimer un hôtel");
            Console.WriteLine("8. Supprimer la collection");
            Console.WriteLine("0. Retour au menu principal");
            Console.Write("Choix : ");
        }

        private static void WriteMenu()
        {
            Console.WriteLine();
            Console.WriteLine("Veuillez choisir le lab :");
            Console.WriteLine("***************************** Simple chat **********************************");
            Console.WriteLine("1. Se connecter à un modèle d'IA et le solliciter");
            Console.WriteLine("2. Générer une application de conversation");
            Console.WriteLine("3. Demander une sortie structurée");

            Console.WriteLine("************************ Recherche vectorielle ******************************");
            Console.WriteLine("4. Recherche vectorielle services Azure");
            Console.WriteLine("5. Recherche vectorielle règles équipements");

            Console.WriteLine("************************ Appel des fonctions *********************************");
            Console.WriteLine("6. Appeler une fonction .NET à l'aide d'un modèle");
            Console.WriteLine("7. Appeler une fonction .NET à l'aide d'un modèle avec multi-fonctions");
            Console.WriteLine("8. Appeler manuellement une fonction créer avec AIFunctionFactory");
            Console.WriteLine("9. Appeler une fonction créer avec AIFunctionFactory via Assitant AI");

            Console.WriteLine("***************** Prompt Engineeeing******************************************");
            Console.WriteLine("10. Pr1-Tactic 1: Use delimiters to clearly indicate distinct parts of the input");
            Console.WriteLine("11. Pr1-Tactic 2: Ask the model to generate structured output");
            Console.WriteLine("12. Pr1-Tactic 3: Ask the model to check whether conditions are satisfied");
            Console.WriteLine("13. Pr1-Tactic 4: 'Few-shot' prompting");
            Console.WriteLine("14. Pr2-Tactic 1: Specify the steps required to complete a task");
            Console.WriteLine("15. Pr2-Tactic 2: Instruct the model to work out its own solution before rushing to a conclusion");
            Console.WriteLine("16. Model Limitations: Hallucinations");
            Console.WriteLine("17. Iterative prompts");
            Console.WriteLine("18. Summarizing prompts");
            Console.WriteLine("19. Inferring prompts");
            Console.WriteLine("20. Expanding prompts");
            Console.WriteLine("21. Undestand chat roles ");
            Console.WriteLine("22. Simuler la mémoire en fournissant l'historique");
            Console.WriteLine("23. OrderBot: chatbot de prise de commandes de pizza");
            Console.WriteLine("24. OrderBot: chatbot de prise de commandes de pizza aveec IChatClient");

            Console.WriteLine("******************* Ingestion des données et RAG ******************************");
            Console.WriteLine("25. Data Ingestion sample using PostgreSQL/pgvector");
            Console.WriteLine("26. Pdf data Ingestion sample using PostgreSQL/pgvector");

            Console.WriteLine("******************* Recherche d'hôtels avec pgvector ***********************");
            Console.WriteLine("27. Ouvrir le lab de recherche vectorielle des hôtels");

            Console.WriteLine("exit ou quit. Quitter");
            Console.Write("Choix : ");
        }
    }
}
