using System.Text.Json;

if (args is not ["--probe"])
{
    Console.Error.WriteLine("Usage: QiVision.ReferenceProduct --probe");
    return 2;
}

Console.WriteLine(JsonSerializer.Serialize(new
{
    schema = "qivision.reference-product-probe/v1",
    product = "qivision.reference-product",
    capability = "zero-business-build-proof",
    status = "ready"
}));
return 0;
