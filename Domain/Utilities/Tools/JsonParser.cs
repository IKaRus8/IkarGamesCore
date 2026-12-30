using System;
using Newtonsoft.Json;
using Core.Utilities.Tools.Logger;

namespace Core.Utilities.Tools
{
    public static class JsonParser
    {
        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                CustomLogger.LogError("json is null or empty");

                return default;
            }

            T result;

            try
            {
                result = JsonConvert.DeserializeObject<T>(json);
            }
            catch (Exception e)
            {
                CustomLogger.LogException(e);

                result = default;
            }

            return result;
        }
    }
}