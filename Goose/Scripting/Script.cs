namespace Goose.Scripting
{
    public class Script<T> : IScript
    {
        public string FilePath { get; set; }

        public T Object { get; private set; } = default!;

        public Script(string filePath)
        {
            this.FilePath = filePath;

            LoadScript();
        }

        public void LoadScript()
        {
            this.Object = Compile();
        }

        public Action CompileForSwap()
        {
            var compiled = Compile();
            return () => this.Object = compiled;
        }

        private T Compile()
        {
            if (!File.Exists(this.FilePath))
                throw new FileNotFoundException("Couldn't find script " + this.FilePath);

            string scriptContents = File.ReadAllText(this.FilePath);

            var scriptType = ScriptCompiler.Compile(this.FilePath, scriptContents);

            return (T)Activator.CreateInstance(scriptType)!;
        }
    }
}
