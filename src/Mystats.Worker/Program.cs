using Mystats.Worker;

// Commands: (none) runs the worker; `--healthcheck` is the container's HEALTHCHECK; `seed-secrets` copies the secrets
// from the Windows Credential Manager to AWS Secrets Manager (run once by the owner, on Windows); `payee-rule` writes what the
// owner says about a payee, on the server.
return args switch
{
    ["--healthcheck"] => Heartbeat.Check(),
    ["seed-secrets", .. var options] => SeedSecretsCommand.Run(options, Console.Out),
    ["payee-rule", .. var options] => await PayeeRuleCommand.RunAsync(options, Console.In, Console.Out),
    _ => await WorkerApp.RunAsync(args),
};
