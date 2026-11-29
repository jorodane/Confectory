using Confectory.Headless.Contracts;

namespace Confectory.Headless.ExamplePack;

public sealed class CounterPack : IFunction
{
    public long Invoke(IReadOnlyData data, long argument) => checked(data.GetInt64("Count") + argument);
}
