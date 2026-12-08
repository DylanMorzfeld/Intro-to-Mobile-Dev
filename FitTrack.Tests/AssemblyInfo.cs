// The integration tests set process-wide environment variables to configure the API, so the
// test classes run one after another instead of in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
