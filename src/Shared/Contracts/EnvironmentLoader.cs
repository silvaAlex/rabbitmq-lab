using DotNetEnv;

namespace Shared.Contracts
{
    public static class EnvironmentLoader
    {
        public static void Load()
        {
            var currentDirectory = new DirectoryInfo(Directory.GetCurrentDirectory());

            while (currentDirectory is not null)
            {
                var envPath = Path.Combine(currentDirectory.FullName, ".env");

                if (File.Exists(envPath))
                {
                    Env.Load(envPath);
                    return;
                }

                currentDirectory = currentDirectory.Parent;
            }

            throw new FileNotFoundException("Could not find .env file in the current directory or any parent directories.");
        }
    }
}