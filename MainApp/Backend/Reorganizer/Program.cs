using System;
using System.IO;

namespace Reorganizer
{
    class Program
    {
        static void Main(string[] args)
        {
            // The Reorganizer project is in Backend/Reorganizer, so basePath is one level up
            string basePath = Path.GetFullPath("..");
            if (!File.Exists(Path.Combine(basePath, "MainApp.sln")))
            {
                // Fallback: assume the script is run directly from Backend (e.g., if compiled and executed there)
                basePath = Path.GetFullPath(".");
                if (!File.Exists(Path.Combine(basePath, "MainApp.sln")))
                {
                    Console.WriteLine("Error: MainApp.sln not found. Open a terminal in 'MainApp/Backend/Reorganizer' and run 'dotnet run'.");
                    return;
                }
            }

            string srcPath = Path.Combine(basePath, "src");
            string[] projects = new[] { "Api", "Application", "Domain", "Infrastructure", "Workers", "Tests" };

            foreach (var proj in projects)
            {
                string oldFolderName = $"MainApp.{proj}";
                string oldFolderPath = Path.Combine(srcPath, oldFolderName);
                string newFolderPath = Path.Combine(basePath, proj);

                if (Directory.Exists(oldFolderPath))
                {
                    Console.WriteLine($"Moving folder {oldFolderPath} -> {newFolderPath}");
                    Directory.Move(oldFolderPath, newFolderPath);
                }

                string oldCsprojPath = Path.Combine(newFolderPath, $"{oldFolderName}.csproj");
                string newCsprojPath = Path.Combine(newFolderPath, $"{proj}.csproj");

                if (File.Exists(oldCsprojPath))
                {
                    Console.WriteLine($"Renaming {oldCsprojPath} -> {newCsprojPath}");
                    File.Move(oldCsprojPath, newCsprojPath);
                }
            }

            if (Directory.Exists(srcPath) && Directory.GetFileSystemEntries(srcPath).Length == 0)
            {
                Directory.Delete(srcPath);
                Console.WriteLine($"Deleted empty folder: {srcPath}");
            }

            string slnPath = Path.Combine(basePath, "MainApp.sln");
            if (File.Exists(slnPath))
            {
                string slnContent = File.ReadAllText(slnPath);
                foreach (var proj in projects)
                {
                    slnContent = slnContent.Replace($"MainApp.{proj}.csproj", $"{proj}.csproj");
                    slnContent = slnContent.Replace($"\"MainApp.{proj}\"", $"\"{proj}\"");
                }
                File.WriteAllText(slnPath, slnContent);
                Console.WriteLine($"Updated file {slnPath}");
            }

            foreach (var proj in projects)
            {
                string csprojPath = Path.Combine(basePath, proj, $"{proj}.csproj");
                if (File.Exists(csprojPath))
                {
                    string content = File.ReadAllText(csprojPath);
                    foreach (var p in projects)
                    {
                        content = content.Replace($"MainApp.{p}.csproj", $"{p}.csproj");
                    }
                    File.WriteAllText(csprojPath, content);
                    Console.WriteLine($"Updated references in {csprojPath}");
                }
            }

            Console.WriteLine("Done! You can now run 'dotnet build MainApp.sln'.");
        }
    }
}
