using System.Text.Json;

namespace Neotales.Docker.Tests
{

    public sealed class ContainerStatsTests
    {
        [Fact]
        public void Compact_stats_parser_projects_the_metrics_used_by_docker_stats()
        {
            const string json = """
                {
                  "read": "2026-09-19T00:00:00Z",
                  "name": "/web",
                  "id": "container-id",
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
                      { "op": "write", "value": 10 }
                    ]
                  },
                  "pids_stats": { "current": 1 }
                }
                """;

            ContainerStatsSample sample = JsonSerializer.Deserialize<ContainerStatsSample>(json)!;

            Assert.Equal(200, sample.CpuTotal);
            Assert.Equal(1000, sample.SystemCpuUsage);
            Assert.Equal(1024, sample.MemoryUsage);
            Assert.Equal(1000, sample.NetworkReceived);
            Assert.Equal(84, sample.NetworkSent);
            Assert.Equal(1450000, sample.BlockRead);
            Assert.Equal(10, sample.BlockWrite);
            Assert.Equal(1, sample.PidsCurrent);
        }

        [Fact]
        public void Response_properties_remain_readable_without_retaining_the_parser_document()
        {
            const string json = """
                {
                  "read": "2026-09-19T00:00:00Z",
                  "name": "/web",
                  "id": "container-id",
                  "cpu_stats": { "online_cpus": 4 },
                  "memory_stats": { "usage": 10, "limit": 20 }
                }
                """;

            ContainerStatsResponse response = JsonSerializer.Deserialize<ContainerStatsResponse>(json)!;

            Assert.Equal(4, response.CpuStats.GetProperty("online_cpus").GetInt32());
            Assert.Equal(10, response.MemoryStats.GetProperty("usage").GetInt64());
            Assert.Equal(4, response.CompactSample!.OnlineCpus);
        }
    }
}
