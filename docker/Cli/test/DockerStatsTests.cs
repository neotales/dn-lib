using System.Text.Json;

namespace Neotales.Docker.Cli.Tests
{
    public sealed class DockerStatsTests
    {
        [Fact]
        public void Sample_matches_docker_stats_arithmetic()
        {
            ContainerStatsResponse sample = JsonSerializer.Deserialize<ContainerStatsResponse>(
                """
                {
                  "id": "c75a251e26afextra",
                  "name": "/web",
                  "cpu_stats": {
                    "online_cpus": 2,
                    "system_cpu_usage": 1000,
                    "cpu_usage": { "total_usage": 200 }
                  },
                  "precpu_stats": {
                    "system_cpu_usage": 500,
                    "cpu_usage": { "total_usage": 100 }
                  },
                  "memory_stats": {
                    "usage": 2048,
                    "limit": 4096,
                    "stats": { "inactive_file": 1024 }
                  },
                  "networks": {
                    "eth0": { "rx_bytes": 1000, "tx_bytes": 84 }
                  },
                  "blkio_stats": {
                    "io_service_bytes_recursive": [
                      { "op": "read", "value": 1450000 },
                      { "op": "write", "value": 0 }
                    ]
                  },
                  "pids_stats": { "current": 1 }
                }
                """)!;

            string[] cells = DockerStats.Cells(sample);

            Assert.Equal(
                [
                    "c75a251e26af",
                    "web",
                    "40.00%",
                    "1KiB / 4KiB",
                    "25.00%",
                    "1kB / 84B",
                    "1.45MB / 0B",
                    "1",
                ],
                cells);
        }
    }
}
