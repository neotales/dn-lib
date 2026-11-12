namespace Neotales.Resilience
{

    /// <summary>
    /// Marks the resilience core assembly.
    /// </summary>
    /// <remarks>
    /// A consumer that loads several Neotales assemblies into one process, typically a
    /// plugin host, needs a type it can name to find out which one carries the policies.
    /// The type carries nothing: it exists to be found, and a pipeline does not read it.
    /// </remarks>
    public static class AssemblyMarker;
}
