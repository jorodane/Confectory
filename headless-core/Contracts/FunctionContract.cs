namespace Confectory.Headless.Contracts;

public interface IReadOnlyData
{
    long GetInt64(string field);
    string GetString(string field);
    bool GetBoolean(string field);
}

// The prototype supports this single, explicit ABI. Artifact IDs identify
// immutable compiled implementations; the function ID is independent of them.
public interface IFunction
{
    long Invoke(IReadOnlyData data, long argument);
}
