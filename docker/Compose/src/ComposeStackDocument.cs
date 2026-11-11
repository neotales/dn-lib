namespace Neotales.Docker.Compose
{

    /// <summary>
    /// Distinguishes a classic Swarm stack file from a Compose Specification
    /// document. Classification does not plan or deploy a stack.
    /// </summary>
    public enum ComposeDocumentKind
    {
        /// <summary>
        /// Specification-oriented: <c>develop</c>, <c>include</c>, or
        /// <c>watch</c>, or neither a v3 version scalar nor <c>deploy</c>.
        /// </summary>
        LocalSpecification,

        /// <summary>
        /// Stack-oriented: Compose file version 3.x and/or <c>deploy</c>,
        /// without Specification-only features.
        /// </summary>
        SwarmStack,

        /// <summary>
        /// Both stack-ish <c>deploy</c>/v3 hints and Specification-only
        /// features appear in the same document.
        /// </summary>
        Mixed,
    }

    /// <summary>
    /// Classifies a parsed Compose document or project. Classification does not deploy. Stack
    /// deploy is Engine APIs, not a CLI process.
    /// </summary>
    public static class ComposeStackDocument
    {
        /// <summary>
        /// Inspects YAML keys on a parsed document: version 3.x, service <c>deploy</c>, top-level
        /// <c>include</c>, and <c>develop</c>/<c>develop.watch</c>.
        /// </summary>
        /// <param name="document">
        /// The parsed document the operation acts on.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeDocumentKind Classify(ComposeDocument document)
        {
            ArgumentNullException.ThrowIfNull(document);
            if (document.Root is not ComposeMappingNode root)
            {
                return ComposeDocumentKind.LocalSpecification;
            }

            return Classify(Inspect(root));
        }

        /// <summary>
        /// Inspects resolved services. <c>version</c> and <c>include</c> are not on <see
        /// cref="ComposeProject"/>; callers that need those signals should classify the <see
        /// cref="ComposeDocument"/> instead. Deploy is visible only when it was parsed onto the
        /// service.
        /// </summary>
        /// <param name="project">
        /// The resolved project the operation acts on.
        /// </param>
        /// <returns>
        /// The requested value.
        /// </returns>
        public static ComposeDocumentKind Classify(ComposeProject project)
        {
            ArgumentNullException.ThrowIfNull(project);
            var hasDeploy = false;
            var hasWatch = false;
            foreach (var service in project.Services.Values)
            {
                if (service.Deploy is not null)
                {
                    hasDeploy = true;
                }

                if (service.DevelopWatch.Count > 0)
                {
                    hasWatch = true;
                }
            }

            return Classify(new Features(HasVersion3: false, HasDeploy: hasDeploy, HasSpecOnly: hasWatch));
        }

        private static ComposeDocumentKind Classify(Features features)
        {
            var stackish = features.HasVersion3 || features.HasDeploy;
            if (stackish && features.HasSpecOnly)
            {
                return ComposeDocumentKind.Mixed;
            }

            if (stackish)
            {
                return ComposeDocumentKind.SwarmStack;
            }

            return ComposeDocumentKind.LocalSpecification;
        }

        private static Features Inspect(ComposeMappingNode root)
        {
            var hasVersion3 = IsVersion3Scalar(MappingValue(root, "version"));
            var hasInclude = MappingValue(root, "include") is not null;
            var hasDeploy = false;
            var hasDevelopOrWatch = false;
            if (MappingValue(root, "services") is ComposeMappingNode services)
            {
                foreach (var entry in services.Entries)
                {
                    if (entry.Value is not ComposeMappingNode service)
                    {
                        continue;
                    }

                    if (MappingValue(service, "deploy") is not null)
                    {
                        hasDeploy = true;
                    }

                    if (MappingValue(service, "develop") is not null)
                    {
                        hasDevelopOrWatch = true;
                    }
                }
            }

            return new Features(
                HasVersion3: hasVersion3,
                HasDeploy: hasDeploy,
                HasSpecOnly: hasInclude || hasDevelopOrWatch);
        }

        private static ComposeNode? MappingValue(ComposeMappingNode map, string key)
        {
            foreach (var entry in map.Entries)
            {
                if (string.Equals(entry.Key.Value, key, StringComparison.Ordinal))
                {
                    return entry.Value;
                }
            }

            return null;
        }

        private static bool IsVersion3Scalar(ComposeNode? node)
        {
            if (node is not ComposeScalarNode scalar)
            {
                return false;
            }

            var value = scalar.Value.Trim();
            if (value == "3")
            {
                return true;
            }

            if (!value.StartsWith("3.", StringComparison.Ordinal)
                || value.Length < 3)
            {
                return false;
            }

            for (var index = 2; index < value.Length; index++)
            {
                if (!char.IsAsciiDigit(value[index]))
                {
                    return false;
                }
            }

            return true;
        }

        private readonly record struct Features(bool HasVersion3, bool HasDeploy, bool HasSpecOnly);
    }
}
