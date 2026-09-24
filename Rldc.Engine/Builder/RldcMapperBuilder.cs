namespace Rldc.Engine.Builder
{
    public sealed class RldcMapperBuilder
    {
        public RldcMapperBuilder()
        {

        }

        internal RldcInitBlock CreateFor(string command)
        {
            return new RldcInitBlock(command);
        }
    }
}
