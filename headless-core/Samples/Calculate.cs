using Confectory.Headless.Contracts;

public static class FunctionBody
{
    public static long Invoke(IReadOnlyData data, long argument)
        => checked(data.GetInt64("Count") + argument);
}
