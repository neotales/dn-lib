namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Plans a classified Swarm stack. Distinct from
    /// <see cref="DockerComposeExecutor.ApplyAsync"/>. Talks to Engine
    /// Swarm APIs (stack-deploy equivalent). Does not shell out to
    /// <c>docker stack deploy</c> or initialize a Swarm.
    /// </summary>
    public static class ComposeStackPlanner
    {
        /// <summary>
        /// Classifies <paramref name="document"/> and, for <see
        /// cref="ComposeDocumentKind.SwarmStack"/>, delegates to <see
        /// cref="ComposeSwarmPlanner.Create"/>.
        /// </summary>
        /// <param name="document">
        /// The parsed document the operation acts on.
        /// </param>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeSwarmPlan Create(
            ComposeDocument document,
            ComposeProject project,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(document);
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(capabilities);
            ArgumentNullException.ThrowIfNull(options);
            RequireStackPlanning(document, project, options);
            return ComposeSwarmPlanner.Create(project, capabilities, options);
        }

        /// <summary>
        /// Classifies <paramref name="project"/> and, for <see cref="ComposeDocumentKind.SwarmStack"/>,
        /// delegates to <see cref="ComposeSwarmPlanner.Create"/>.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="capabilities">
        /// What the target daemon reported it supports, which is what decides whether a plan is
        /// expressed as Swarm or as plain containers.
        /// </param>
        /// <param name="options">
        /// Caller-owned settings for the operation. Null means the package default.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeSwarmPlan Create(
            ComposeProject project,
            ComposeDockerCapabilities capabilities,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(capabilities);
            ArgumentNullException.ThrowIfNull(options);
            RequireEnabled(options);
            RequireSwarmStack(ComposeStackDocument.Classify(project));
            return ComposeSwarmPlanner.Create(project, capabilities, options);
        }

        /// <summary>
        /// Throws when a stack document needs a planner this subset does not have, rather than
        /// deploying something subtly different.
        /// </summary>
        /// <param name="document">
        /// The parsed document the operation acts on.
        /// </param>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <param name="options">
        /// The driver options, keyed as the driver spells them.
        /// </param>
        internal static void RequireStackPlanning(
            ComposeDocument document,
            ComposeProject project,
            ComposeSwarmExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(document);
            ArgumentNullException.ThrowIfNull(project);
            ArgumentNullException.ThrowIfNull(options);
            RequireEnabled(options);
            RequireSwarmStack(ComposeStackDocument.Classify(document));
        }

        private static void RequireEnabled(ComposeSwarmExecutionOptions options)
        {
            if (!options.Enabled)
            {
                throw new DockerConfigurationException(
                    "Stack planning requires explicit opt-in.");
            }
        }

        private static void RequireSwarmStack(ComposeDocumentKind kind)
        {
            if (kind == ComposeDocumentKind.SwarmStack)
            {
                return;
            }

            throw new DockerConfigurationException(
                $"Compose document kind '{kind}' cannot be planned as a stack.");
        }
    }
}
