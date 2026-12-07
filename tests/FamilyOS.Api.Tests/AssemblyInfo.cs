using Xunit;

// Integration-test factories use isolated PostgreSQL containers but configure the
// API through process-wide environment variables. Running class fixtures in parallel
// can swap connection strings while another host is starting, causing cross-test
// database access and migration races. Keep these integration tests deterministic.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
