using Encode2It.Encoders;
using Encode2It.Core;
using Encode2It.Schemas.Inputs.Listing;
using System.Text.Json;
using XmlTvSharp;
using System.Runtime.ExceptionServices;
using XmlTvSharp.Models;
using AnyAscii;

namespace Encode2It.Inputs;

public class ListingsInputs(HttpClient client)
{
    private readonly Logger Log = new("Inputs - Listing");
    private static string StringCleaner(string str)
    {
        // Remove newlines and |. Transliterate Unicode characters.
        return str.Replace("|", "").Replace(Environment.NewLine, "").Transliterate();
    }

    private readonly HttpClient Client = client;

    private readonly string[] MovieCategories = ["movie"];
    private readonly string[] KidsCategories = ["kids","family","children","childrens","disney"];
    private readonly string[] SportsCategories = ["sports","basketball","baseball","football"];
    private readonly string[] NewsCategories = ["news","talk","information","weather","shopping","journalism","documentary","current affairs"];
    private List<Listing> XMLTVProcess(XmlTvDocument result)
    {
        if (result != null)
        {
            Dictionary<string, string[]> channels = [];
            channels[string.Empty] = ["0", "UNKN"];

            int number = 1;

            foreach (XmlTvChannel channel in result.Channels)
            {
                bool foundNum = false;
                bool foundID = false;
                string channelId = (channel.Id.Split(".").FirstOrDefault() ?? "").ToUpper();
                int num = number;
                if (channel.DisplayNames.Count > 0)
                {
                    foreach (XmlTvLocalizedText xmlTv in channel.DisplayNames)
                    {
                        string[] spiltText = xmlTv.Value.Split(" ");

                        if (spiltText.Length >= 2)
                        {
                            if (!foundNum)
                            {
                                if (Int32.TryParse(spiltText[0], out num))
                                {
                                    foundNum = true;
                                    foundID = true;
                                    channelId = spiltText[1].Replace(" ", "").ToUpper();
                                }
                                else
                                {
                                    if (!foundID)
                                    {
                                        foundID = true;
                                        channelId = xmlTv.Value.Replace(" ", "").ToUpper();
                                    }
                                }
                            }
                            else if (!foundID)
                            {
                                foundID = true;
                                channelId = xmlTv.Value.Replace(" ", "").ToUpper();
                            }

                        }
                        else
                        {
                            if (Int32.TryParse(xmlTv.Value, out int tempNum))
                            {
                                if (!foundNum)
                                {
                                    foundNum = true;
                                    num = tempNum;
                                }

                            }
                            else
                            {
                                if (!foundID)
                                {
                                    foundID = true;
                                    channelId = xmlTv.Value.Replace(" ", "").ToUpper();
                                }
                            }
                        }

                    }
                }

                channelId = channelId.Length > 6 ? channelId[0..6] : channelId;

                string[] names = [num.ToString(), channelId];
                channels[channel.Id] = names;
                if (!foundNum)
                {
                    number += 1;
                }

            }

            List<string> channelswprograms = [];

            List<Listing> listings = [];
            foreach (XmlTvProgramme program in result.Programmes)
            {
                string zap2it_epi = "";
                string? onscreen = null;
                ListingTypes type = ListingTypes.Default;

                foreach (XmlTvEpisodeNumber epiNum in program.EpisodeNumbers)
                {
                    if (epiNum.System == "dd_progid")
                    {
                        if (zap2it_epi == "")
                        {
                            zap2it_epi = epiNum.Value ?? "";
                        }
                    }
                    else if (epiNum.System == "onscreen")
                    {
                        onscreen = epiNum.Value;
                    }
                }

                foreach (XmlTvLocalizedText category in program.Categories)
                {
                    foreach (string test in NewsCategories)
                    {
                        if (category.Value.Contains(test, StringComparison.CurrentCultureIgnoreCase))
                        {
                            type = ListingTypes.News;
                        }
                    }
                    foreach (string test in SportsCategories)
                    {
                        if (category.Value.Contains(test, StringComparison.CurrentCultureIgnoreCase))
                        {
                            type = ListingTypes.Sports;
                        }
                    }
                    foreach (string test in KidsCategories)
                    {
                        if (category.Value.Contains(test, StringComparison.CurrentCultureIgnoreCase))
                        {
                            type = ListingTypes.Kids;
                        }
                    }
                    foreach (string test in MovieCategories)
                    {
                        if (category.Value.Contains(test, StringComparison.CurrentCultureIgnoreCase))
                        {
                            type = ListingTypes.Movies;
                        }
                    }

                }

                string[]? starratingfrac = program.StarRatings?.FirstOrDefault()?.Value.Split("/") ?? null;
                float? starrating = null;
                if (starratingfrac != null)
                {
                    starrating = starratingfrac.Length == 2 ? Convert.ToInt32(starratingfrac[0]) / Convert.ToInt32(starratingfrac[1]) * 5 : 0;
                }

                string title = StringCleaner(program.Titles.FirstOrDefault()?.Value ?? "Unknown Program");

                listings.Add(new()
                {
                    ChannelNumber = Convert.ToInt16(channels[program.ChannelId][0]),
                    Callsign = StringCleaner(channels[program.ChannelId][1]),
                    Time = program.Start.ToDateTimeOffset().UtcDateTime,
                    Duration = (int)(program.Length?.Value ?? (int)(program.Stop != null ? (program.Stop.ToDateTimeOffset() - program.Start.ToDateTimeOffset()).TotalSeconds : 60)),
                    Titles = [title, "", "", "", ""],
                    RatingA = StringCleaner(program.Ratings?.Count > 0 ? (program.Ratings.FirstOrDefault()?.Value.ToString() ?? "").Replace("|", "") : "UR"),
                    Subtitle = StringCleaner(program.SubTitles.FirstOrDefault()?.Value ?? ""),
                    Description = StringCleaner(program.Descriptions.FirstOrDefault()?.Value ?? ""),
                    Country = StringCleaner(program.Countries.FirstOrDefault()?.Value ?? ""),
                    Category = StringCleaner(program.Categories.FirstOrDefault()?.Value ?? ""),
                    StarRating = (int)(starrating ?? 0),
                    Episode = onscreen ?? "",
                    ProgramType = type
                });

                if (!channelswprograms.Contains(program.ChannelId))
                {
                    channelswprograms.Add(program.ChannelId);
                }
            }

            // Add listings for channels without programs
            foreach (XmlTvChannel channel in result.Channels)
            {
                if (!channelswprograms.Contains(channel.Id))
                {
                    listings.Add(new()
                    {
                        ChannelNumber = Convert.ToInt16(channels[channel.Id][0]),
                        Callsign = StringCleaner(channels[channel.Id][1]),
                        Duration = 72000,
                        Titles = [
                            StringCleaner(channel.DisplayNames.FirstOrDefault()?.Value ?? channels[channel.Id][1]),
                            "",
                            "",
                            StringCleaner(channels[channel.Id][1]),
                            ""
                        ],
                        Subtitle = "",
                        RatingA = "",
                        ProgramType = ListingTypes.Invisible,
                        Description = "",
                        Category = ""
                    });
                }

            }

            return listings;
        }
        else
        {
            Log.Error("Unable to parse XMLTV");
            return [];
        }
    }

    public async Task<List<Listing>> MistStreaming(string api)
    {
        try
        {
            HttpResponseMessage response = await Client.GetAsync(api);
            response.EnsureSuccessStatusCode();
            string responseBody = await response.Content.ReadAsStringAsync();

            MistStreamingPublicChannel[]? publicChannels = JsonSerializer.Deserialize<MistStreamingPublicChannel[]>(responseBody);
            if (publicChannels != null)
            {
                List<Listing> listings = [];
                Random rnd = new();
                foreach (MistStreamingPublicChannel publicChannel in publicChannels)
                {
                    ListingTypes type = ListingTypes.Invisible;
                    if (publicChannel.is_public)
                    {
                        if (publicChannel.channel_status == "online")
                        {
                            if (publicChannel.channel_category != null)
                            {
                                if (publicChannel.channel_category.Any("Movie".Contains))
                                {
                                    type = ListingTypes.Movies;
                                }
                                else if (publicChannel.channel_category.Any("News".Contains))
                                {
                                    type = ListingTypes.News;
                                }
                                else if (publicChannel.channel_category.Any("Sports".Contains))
                                {
                                    type = ListingTypes.Sports;
                                }
                                else if (publicChannel.channel_category.Any("Information".Contains))
                                {
                                    type = ListingTypes.News;
                                }
                                else if (publicChannel.channel_category.Any("Shopping".Contains))
                                {
                                    type = ListingTypes.News;
                                }
                                else if (publicChannel.channel_category.Any("Weather".Contains))
                                {
                                    type = ListingTypes.News;
                                }
                                else
                                {
                                    type = ListingTypes.Default;
                                }
                            }
                            else
                            {
                                type = ListingTypes.Default;
                            }
                        }
                    }
                    listings.Add(new()
                    {
                        ChannelNumber = publicChannel.channel_number ?? -1,
                        Callsign = StringCleaner(publicChannel.channel_id.ToUpper()),
                        Duration = 72000,
                        Titles = [
                            StringCleaner(publicChannel.title ?? publicChannel.channel_id.ToUpper()),
                            "",
                            "",
                            StringCleaner(publicChannel.channel_id.ToUpper()),
                            ""
                        ],
                        Subtitle = "",
                        RatingA = "",
                        ProgramType = type,
                        Description = StringCleaner(publicChannel.channel_description ?? ""),
                        Category = ((publicChannel.channel_category ?? [""]).Length == 0 ? [""] : (publicChannel.channel_category ?? [""]))[0]
                    });
                }

                return listings;
            }
            else
            {
                Log.Error("Cannot parse Mist Streaming data.");
                return [];
            }
        }
        catch (Exception ex)
        {
            Log.Error("Unable to grab Mist Streaming data: " + ex.ToString());
            var edi = ExceptionDispatchInfo.Capture(ex);
            edi.Throw();
            return [];
        }
    }

    public async Task<List<Listing>> Zap2ItDelimited(string path)
    {
        try
        {
            string contents = File.ReadAllText(path);

            Delimited publicChannels = new();
            publicChannels.Read(contents);

            Listings listings = new();
            await Task.Run(() => listings.Read(publicChannels));

            return listings.Listing;

        }
        catch (Exception ex)
        {
            Log.Error("Unable to grab Zap2It data: " + ex.ToString());
            var edi = ExceptionDispatchInfo.Capture(ex);
            edi.Throw();
            return [];
        }
    }

    public async Task<List<Listing>> Zap2ItDelimitedURL(string api)
    {
        try
        {
            
            HttpResponseMessage response = await Client.GetAsync(api);
            response.EnsureSuccessStatusCode();
            string responseBody = await response.Content.ReadAsStringAsync();

            Delimited publicChannels = new();
            publicChannels.Read(responseBody);

            Listings listings = new();
            listings.Read(publicChannels);

            return listings.Listing;

        }
        catch (Exception ex)
        {
            Log.Error("Unable to grab Zap2It data: " + ex.ToString());
            var edi = ExceptionDispatchInfo.Capture(ex);
            edi.Throw();
            return [];
        }
    }

    public async Task<List<Listing>> XMLTV(string path)
    {
        // Code taken from example: https://github.com/eddami/XmlTvSharp/tree/main

        // Read all TV channels and programmes asynchronously
        var result = await XmlTvReader.ReadAsync(path, new XmlTvReaderOptions { UnknownElementHandling = XmlTvUnknownContentHandling.Ignore, UnknownAttributeHandling = XmlTvUnknownContentHandling.Ignore });

        return XMLTVProcess(result);

    }

    public async Task<List<Listing>> XMLTVHTTP(string url)
    {
        // Code taken from example: https://github.com/eddami/XmlTvSharp/tree/main

        // Grab XMLTV
        var response = await Client.GetAsync(url);
        StringReader reader = new(await response.Content.ReadAsStringAsync());

        // Read all TV channels and programmes asynchronously
        var result = await XmlTvReader.ReadAsync(reader, new XmlTvReaderOptions { UnknownElementHandling = XmlTvUnknownContentHandling.Ignore, UnknownAttributeHandling = XmlTvUnknownContentHandling.Ignore });


        return XMLTVProcess(result);
    }
}
