using Examples;

// The folder for the files, or the current one: dotnet run -- C:/Temp
OwnInvoiceDesignExample.Create(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
