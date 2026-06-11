namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public static class CabinetIndexErrorCatalog
    {
        public const string PolicyNotFound = "CABIDX_POLICY_NOT_FOUND";
        public const string PolicyAmbiguous = "CABIDX_POLICY_AMBIGUOUS";
        public const string ProviderNotFound = "CABIDX_PROVIDER_NOT_FOUND";
        public const string ProviderDuplicated = "CABIDX_PROVIDER_DUPLICATED";
        public const string ParametersInvalid = "CABIDX_PARAMETERS_INVALID";
        public const string SeedInvalid = "CABIDX_SEED_INVALID";
        public const string SeedProviderRequired = "CABIDX_SEED_PROVIDER_REQUIRED";
        public const string SeedVersionUnsupported = "CABIDX_SEED_VERSION_UNSUPPORTED";
        public const string SeedPayloadInvalid = "CABIDX_SEED_PAYLOAD_INVALID";
        public const string EffectiveFieldsInvalid = "CABIDX_EFFECTIVE_FIELDS_INVALID";
    }
}
