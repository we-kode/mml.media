using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Media.DBContext.Migrations
{
    /// <inheritdoc />
    public partial class Changed_LanguagesToCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TEMP TABLE language_codes (name text PRIMARY KEY, code text NOT NULL, position integer NOT NULL) ON COMMIT DROP;
                INSERT INTO language_codes (name, code, position) VALUES
                    ('zxx', 'zxx', 0), ('musik', 'zxx', 0), ('instrumental', 'zxx', 0), ('музыка', 'zxx', 0), ('музика', 'zxx', 0), ('und', 'und', 1),
                    ('unbekannt', 'und', 1), ('unknown', 'und', 1), ('неизвестно', 'und', 1), ('невідомо', 'und', 1), ('ab', 'ab', 2), ('abchasisch', 'ab', 2),
                    ('abkhazian', 'ab', 2), ('абхазский', 'ab', 2), ('абхазька', 'ab', 2), ('ady', 'ady', 3), ('adygeisch', 'ady', 3), ('adyghe', 'ady', 3),
                    ('адыгейский', 'ady', 3), ('адигейська', 'ady', 3), ('af', 'af', 4), ('afrikaans', 'af', 4), ('африкаанс', 'af', 4), ('sq', 'sq', 5),
                    ('albanisch', 'sq', 5), ('albanian', 'sq', 5), ('албанский', 'sq', 5), ('албанська', 'sq', 5), ('am', 'am', 6), ('amharisch', 'am', 6),
                    ('amharic', 'am', 6), ('амхарский', 'am', 6), ('амхарська', 'am', 6), ('ar', 'ar', 7), ('arabisch', 'ar', 7), ('arabic', 'ar', 7),
                    ('арабский', 'ar', 7), ('арабська', 'ar', 7), ('arc', 'arc', 8), ('aramäisch', 'arc', 8), ('aramaic', 'arc', 8), ('арамейский', 'arc', 8),
                    ('арамейська', 'arc', 8), ('hy', 'hy', 9), ('armenisch', 'hy', 9), ('armenian', 'hy', 9), ('армянский', 'hy', 9), ('вірменська', 'hy', 9),
                    ('az', 'az', 10), ('aserbaidschanisch', 'az', 10), ('azerbaijani', 'az', 10), ('азербайджанский', 'az', 10), ('азербайджанська', 'az', 10), ('as', 'as', 11),
                    ('assamesisch', 'as', 11), ('assamese', 'as', 11), ('ассамский', 'as', 11), ('ассамська', 'as', 11), ('av', 'av', 12), ('awarisch', 'av', 12),
                    ('avaric', 'av', 12), ('аварский', 'av', 12), ('аварська', 'av', 12), ('ay', 'ay', 13), ('aymara', 'ay', 13), ('аймара', 'ay', 13),
                    ('ba', 'ba', 14), ('baschkirisch', 'ba', 14), ('bashkir', 'ba', 14), ('башкирский', 'ba', 14), ('башкирська', 'ba', 14), ('eu', 'eu', 15),
                    ('baskisch', 'eu', 15), ('basque', 'eu', 15), ('баскский', 'eu', 15), ('баскська', 'eu', 15), ('bn', 'bn', 16), ('bengalisch', 'bn', 16),
                    ('bangla', 'bn', 16), ('бенгальский', 'bn', 16), ('бенгальська', 'bn', 16), ('bengali', 'bn', 16), ('my', 'my', 17), ('birmanisch', 'my', 17),
                    ('burmese', 'my', 17), ('бирманский', 'my', 17), ('бірманська', 'my', 17), ('bs', 'bs', 18), ('bosnisch', 'bs', 18), ('bosnian', 'bs', 18),
                    ('боснийский', 'bs', 18), ('боснійська', 'bs', 18), ('br', 'br', 19), ('bretonisch', 'br', 19), ('breton', 'br', 19), ('бретонский', 'br', 19),
                    ('бретонська', 'br', 19), ('bg', 'bg', 20), ('bulgarisch', 'bg', 20), ('bulgarian', 'bg', 20), ('болгарский', 'bg', 20), ('болгарська', 'bg', 20),
                    ('bua', 'bua', 21), ('burjatisch', 'bua', 21), ('buriat', 'bua', 21), ('бурятский', 'bua', 21), ('бурятська', 'bua', 21), ('ceb', 'ceb', 22),
                    ('cebuano', 'ceb', 22), ('себуано', 'ceb', 22), ('себуанська', 'ceb', 22), ('zh', 'zh', 23), ('chinesisch', 'zh', 23), ('chinese', 'zh', 23),
                    ('китайский', 'zh', 23), ('китайська', 'zh', 23), ('da', 'da', 24), ('dänisch', 'da', 24), ('danish', 'da', 24), ('датский', 'da', 24),
                    ('данська', 'da', 24), ('de', 'de', 25), ('deutsch', 'de', 25), ('german', 'de', 25), ('немецкий', 'de', 25), ('німецька', 'de', 25),
                    ('dv', 'dv', 26), ('dhivehi', 'dv', 26), ('divehi', 'dv', 26), ('мальдивский', 'dv', 26), ('дивехі', 'dv', 26), ('dz', 'dz', 27),
                    ('dzongkha', 'dz', 27), ('дзонг-кэ', 'dz', 27), ('дзонг-ке', 'dz', 27), ('en', 'en', 28), ('englisch', 'en', 28), ('english', 'en', 28),
                    ('английский', 'en', 28), ('англійська', 'en', 28), ('eo', 'eo', 29), ('esperanto', 'eo', 29), ('эсперанто', 'eo', 29), ('есперанто', 'eo', 29),
                    ('et', 'et', 30), ('estnisch', 'et', 30), ('estonian', 'et', 30), ('эстонский', 'et', 30), ('естонська', 'et', 30), ('ee', 'ee', 31),
                    ('ewe', 'ee', 31), ('эве', 'ee', 31), ('еве', 'ee', 31), ('fo', 'fo', 32), ('färöisch', 'fo', 32), ('faroese', 'fo', 32),
                    ('фарерский', 'fo', 32), ('фарерська', 'fo', 32), ('fil', 'fil', 33), ('filipino', 'fil', 33), ('филиппинский', 'fil', 33), ('філіппінська', 'fil', 33),
                    ('fi', 'fi', 34), ('finnisch', 'fi', 34), ('finnish', 'fi', 34), ('финский', 'fi', 34), ('фінська', 'fi', 34), ('fr', 'fr', 35),
                    ('französisch', 'fr', 35), ('french', 'fr', 35), ('французский', 'fr', 35), ('французька', 'fr', 35), ('gag', 'gag', 36), ('gagausisch', 'gag', 36),
                    ('gagauz', 'gag', 36), ('гагаузский', 'gag', 36), ('гагаузька', 'gag', 36), ('gl', 'gl', 37), ('galicisch', 'gl', 37), ('galician', 'gl', 37),
                    ('галисийский', 'gl', 37), ('галісійська', 'gl', 37), ('lg', 'lg', 38), ('ganda', 'lg', 38), ('ганда', 'lg', 38), ('ka', 'ka', 39),
                    ('georgisch', 'ka', 39), ('georgian', 'ka', 39), ('грузинский', 'ka', 39), ('грузинська', 'ka', 39), ('el', 'el', 40), ('griechisch', 'el', 40),
                    ('greek', 'el', 40), ('греческий', 'el', 40), ('грецька', 'el', 40), ('gn', 'gn', 41), ('guaraní', 'gn', 41), ('guarani', 'gn', 41),
                    ('гуарани', 'gn', 41), ('гуарані', 'gn', 41), ('gu', 'gu', 42), ('gujarati', 'gu', 42), ('гуджарати', 'gu', 42), ('гуджараті', 'gu', 42),
                    ('ht', 'ht', 43), ('haiti-kreolisch', 'ht', 43), ('haitian creole', 'ht', 43), ('гаитянский', 'ht', 43), ('гаїтянська креольська', 'ht', 43), ('ha', 'ha', 44),
                    ('haussa', 'ha', 44), ('hausa', 'ha', 44), ('хауса', 'ha', 44), ('he', 'he', 45), ('hebräisch', 'he', 45), ('hebrew', 'he', 45),
                    ('иврит', 'he', 45), ('іврит', 'he', 45), ('hebraic', 'he', 45), ('еврейский', 'he', 45), ('hi', 'hi', 46), ('hindi', 'hi', 46),
                    ('хинди', 'hi', 46), ('гінді', 'hi', 46), ('hmn', 'hmn', 47), ('hmong', 'hmn', 47), ('хмонг', 'hmn', 47), ('ig', 'ig', 48),
                    ('igbo', 'ig', 48), ('игбо', 'ig', 48), ('ігбо', 'ig', 48), ('id', 'id', 49), ('indonesisch', 'id', 49), ('indonesian', 'id', 49),
                    ('индонезийский', 'id', 49), ('індонезійська', 'id', 49), ('inh', 'inh', 50), ('inguschisch', 'inh', 50), ('ingush', 'inh', 50), ('ингушский', 'inh', 50),
                    ('інгуська', 'inh', 50), ('ga', 'ga', 51), ('irisch', 'ga', 51), ('irish', 'ga', 51), ('ирландский', 'ga', 51), ('ірландська', 'ga', 51),
                    ('is', 'is', 52), ('isländisch', 'is', 52), ('icelandic', 'is', 52), ('исландский', 'is', 52), ('ісландська', 'is', 52), ('it', 'it', 53),
                    ('italienisch', 'it', 53), ('italian', 'it', 53), ('итальянский', 'it', 53), ('італійська', 'it', 53), ('sah', 'sah', 54), ('jakutisch', 'sah', 54),
                    ('yakut', 'sah', 54), ('саха', 'sah', 54), ('якутська', 'sah', 54), ('якутский', 'sah', 54), ('ja', 'ja', 55), ('japanisch', 'ja', 55),
                    ('japanese', 'ja', 55), ('японский', 'ja', 55), ('японська', 'ja', 55), ('jv', 'jv', 56), ('javanisch', 'jv', 56), ('javanese', 'jv', 56),
                    ('яванский', 'jv', 56), ('яванська', 'jv', 56), ('yi', 'yi', 57), ('jiddisch', 'yi', 57), ('yiddish', 'yi', 57), ('идиш', 'yi', 57),
                    ('їдиш', 'yi', 57), ('kbd', 'kbd', 58), ('kabardinisch', 'kbd', 58), ('kabardian', 'kbd', 58), ('кабардинский', 'kbd', 58), ('кабардинська', 'kbd', 58),
                    ('xal', 'xal', 59), ('kalmückisch', 'xal', 59), ('kalmyk', 'xal', 59), ('калмыцкий', 'xal', 59), ('калмицька', 'xal', 59), ('kn', 'kn', 60),
                    ('kannada', 'kn', 60), ('каннада', 'kn', 60), ('yue', 'yue', 61), ('kantonesisch', 'yue', 61), ('cantonese', 'yue', 61), ('кантонский', 'yue', 61),
                    ('кантонська', 'yue', 61), ('kaa', 'kaa', 62), ('karakalpakisch', 'kaa', 62), ('kara-kalpak', 'kaa', 62), ('каракалпакский', 'kaa', 62), ('каракалпацька', 'kaa', 62),
                    ('krc', 'krc', 63), ('karatschaiisch-balkarisch', 'krc', 63), ('karachay-balkar', 'krc', 63), ('карачаево-балкарский', 'krc', 63), ('карачаєво-балкарська', 'krc', 63), ('kk', 'kk', 64),
                    ('kasachisch', 'kk', 64), ('kazakh', 'kk', 64), ('казахский', 'kk', 64), ('казахська', 'kk', 64), ('ca', 'ca', 65), ('katalanisch', 'ca', 65),
                    ('catalan', 'ca', 65), ('каталанский', 'ca', 65), ('каталонська', 'ca', 65), ('km', 'km', 66), ('khmer', 'km', 66), ('кхмерский', 'km', 66),
                    ('кхмерська', 'km', 66), ('rw', 'rw', 67), ('kinyarwanda', 'rw', 67), ('киньяруанда', 'rw', 67), ('кіньяруанда', 'rw', 67), ('ky', 'ky', 68),
                    ('kirgisisch', 'ky', 68), ('kyrgyz', 'ky', 68), ('киргизский', 'ky', 68), ('киргизька', 'ky', 68), ('kv', 'kv', 69), ('komi', 'kv', 69),
                    ('коми', 'kv', 69), ('комі', 'kv', 69), ('kg', 'kg', 70), ('kongolesisch', 'kg', 70), ('kongo', 'kg', 70), ('конго', 'kg', 70),
                    ('конґолезька', 'kg', 70), ('ko', 'ko', 71), ('koreanisch', 'ko', 71), ('korean', 'ko', 71), ('корейский', 'ko', 71), ('корейська', 'ko', 71),
                    ('crh', 'crh', 72), ('krimtatarisch', 'crh', 72), ('crimean tatar', 'crh', 72), ('крымско-татарский', 'crh', 72), ('кримськотатарська', 'crh', 72), ('hr', 'hr', 73),
                    ('kroatisch', 'hr', 73), ('croatian', 'hr', 73), ('хорватский', 'hr', 73), ('хорватська', 'hr', 73), ('kum', 'kum', 74), ('kumükisch', 'kum', 74),
                    ('kumyk', 'kum', 74), ('кумыкский', 'kum', 74), ('кумицька', 'kum', 74), ('ku', 'ku', 75), ('kurdisch', 'ku', 75), ('kurdish', 'ku', 75),
                    ('курдский', 'ku', 75), ('курдська', 'ku', 75), ('lo', 'lo', 76), ('laotisch', 'lo', 76), ('lao', 'lo', 76), ('лаосский', 'lo', 76),
                    ('лаоська', 'lo', 76), ('la', 'la', 77), ('latein', 'la', 77), ('latin', 'la', 77), ('латинский', 'la', 77), ('латинська', 'la', 77),
                    ('lez', 'lez', 78), ('lesgisch', 'lez', 78), ('lezghian', 'lez', 78), ('лезгинский', 'lez', 78), ('лезгінська', 'lez', 78), ('lv', 'lv', 79),
                    ('lettisch', 'lv', 79), ('latvian', 'lv', 79), ('латышский', 'lv', 79), ('латиська', 'lv', 79), ('ln', 'ln', 80), ('lingala', 'ln', 80),
                    ('лингала', 'ln', 80), ('лінгала', 'ln', 80), ('lt', 'lt', 81), ('litauisch', 'lt', 81), ('lithuanian', 'lt', 81), ('литовский', 'lt', 81),
                    ('литовська', 'lt', 81), ('lb', 'lb', 82), ('luxemburgisch', 'lb', 82), ('luxembourgish', 'lb', 82), ('люксембургский', 'lb', 82), ('люксембурзька', 'lb', 82),
                    ('mg', 'mg', 83), ('malagasy', 'mg', 83), ('малагасийский', 'mg', 83), ('малагасійська', 'mg', 83), ('ms', 'ms', 84), ('malaiisch', 'ms', 84),
                    ('malay', 'ms', 84), ('малайский', 'ms', 84), ('малайська', 'ms', 84), ('ml', 'ml', 85), ('malayalam', 'ml', 85), ('малаялам', 'ml', 85),
                    ('mt', 'mt', 86), ('maltesisch', 'mt', 86), ('maltese', 'mt', 86), ('мальтийский', 'mt', 86), ('мальтійська', 'mt', 86), ('mi', 'mi', 87),
                    ('māori', 'mi', 87), ('маори', 'mi', 87), ('маорі', 'mi', 87), ('maori', 'mi', 87), ('mr', 'mr', 88), ('marathi', 'mr', 88),
                    ('маратхи', 'mr', 88), ('маратхі', 'mr', 88), ('chm', 'chm', 89), ('mari', 'chm', 89), ('марийский', 'chm', 89), ('марійська', 'chm', 89),
                    ('mk', 'mk', 90), ('mazedonisch', 'mk', 90), ('macedonian', 'mk', 90), ('македонский', 'mk', 90), ('македонська', 'mk', 90), ('mo', 'mo', 91),
                    ('moldawisch', 'mo', 91), ('moldavian', 'mo', 91), ('молдавский', 'mo', 91), ('молдавська', 'mo', 91), ('mn', 'mn', 92), ('mongolisch', 'mn', 92),
                    ('mongolian', 'mn', 92), ('монгольский', 'mn', 92), ('монгольська', 'mn', 92), ('ne', 'ne', 93), ('nepalesisch', 'ne', 93), ('nepali', 'ne', 93),
                    ('непальский', 'ne', 93), ('непальська', 'ne', 93), ('nl', 'nl', 94), ('niederländisch', 'nl', 94), ('dutch', 'nl', 94), ('нидерландский', 'nl', 94),
                    ('нідерландська', 'nl', 94), ('no', 'no', 95), ('norwegisch', 'no', 95), ('norwegian', 'no', 95), ('норвежский', 'no', 95), ('норвезька', 'no', 95),
                    ('hsb', 'hsb', 96), ('obersorbisch', 'hsb', 96), ('upper sorbian', 'hsb', 96), ('верхнелужицкий', 'hsb', 96), ('верхньолужицька', 'hsb', 96), ('or', 'or', 97),
                    ('oriya', 'or', 97), ('odia', 'or', 97), ('ория', 'or', 97), ('одія', 'or', 97), ('om', 'om', 98), ('oromo', 'om', 98),
                    ('оромо', 'om', 98), ('os', 'os', 99), ('ossetisch', 'os', 99), ('ossetic', 'os', 99), ('осетинский', 'os', 99), ('осетинська', 'os', 99),
                    ('ps', 'ps', 100), ('paschtu', 'ps', 100), ('pashto', 'ps', 100), ('пушту', 'ps', 100), ('fa', 'fa', 101), ('persisch', 'fa', 101),
                    ('persian', 'fa', 101), ('персидский', 'fa', 101), ('перська', 'fa', 101), ('pl', 'pl', 102), ('polnisch', 'pl', 102), ('polish', 'pl', 102),
                    ('польский', 'pl', 102), ('польська', 'pl', 102), ('pt', 'pt', 103), ('portugiesisch', 'pt', 103), ('portuguese', 'pt', 103), ('португальский', 'pt', 103),
                    ('португальська', 'pt', 103), ('pa', 'pa', 104), ('punjabi', 'pa', 104), ('панджаби', 'pa', 104), ('панджабі', 'pa', 104), ('qu', 'qu', 105),
                    ('quechua', 'qu', 105), ('кечуа', 'qu', 105), ('rom', 'rom', 106), ('romani', 'rom', 106), ('romany', 'rom', 106), ('цыганский', 'rom', 106),
                    ('циганська', 'rom', 106), ('ro', 'ro', 107), ('rumänisch', 'ro', 107), ('romanian', 'ro', 107), ('румынский', 'ro', 107), ('румунська', 'ro', 107),
                    ('rn', 'rn', 108), ('rundi', 'rn', 108), ('рунди', 'rn', 108), ('рунді', 'rn', 108), ('ru', 'ru', 109), ('russisch', 'ru', 109),
                    ('russian', 'ru', 109), ('русский', 'ru', 109), ('російська', 'ru', 109), ('gd', 'gd', 110), ('schottisch-gälisch', 'gd', 110), ('scottish gaelic', 'gd', 110),
                    ('гэльский', 'gd', 110), ('шотландська гельська', 'gd', 110), ('sv', 'sv', 111), ('schwedisch', 'sv', 111), ('swedish', 'sv', 111), ('шведский', 'sv', 111),
                    ('шведська', 'sv', 111), ('sr', 'sr', 112), ('serbisch', 'sr', 112), ('serbian', 'sr', 112), ('сербский', 'sr', 112), ('сербська', 'sr', 112),
                    ('sn', 'sn', 113), ('shona', 'sn', 113), ('шона', 'sn', 113), ('sd', 'sd', 114), ('sindhi', 'sd', 114), ('синдхи', 'sd', 114),
                    ('синдхі', 'sd', 114), ('si', 'si', 115), ('singhalesisch', 'si', 115), ('sinhala', 'si', 115), ('сингальский', 'si', 115), ('сингальська', 'si', 115),
                    ('sk', 'sk', 116), ('slowakisch', 'sk', 116), ('slovak', 'sk', 116), ('словацкий', 'sk', 116), ('словацька', 'sk', 116), ('sl', 'sl', 117),
                    ('slowenisch', 'sl', 117), ('slovenian', 'sl', 117), ('словенский', 'sl', 117), ('словенська', 'sl', 117), ('so', 'so', 118), ('somali', 'so', 118),
                    ('сомали', 'so', 118), ('сомалі', 'so', 118), ('es', 'es', 119), ('spanisch', 'es', 119), ('spanish', 'es', 119), ('испанский', 'es', 119),
                    ('іспанська', 'es', 119), ('sw', 'sw', 120), ('suaheli', 'sw', 120), ('swahili', 'sw', 120), ('суахили', 'sw', 120), ('суахілі', 'sw', 120),
                    ('su', 'su', 121), ('sundanesisch', 'su', 121), ('sundanese', 'su', 121), ('сунданский', 'su', 121), ('сунданська', 'su', 121), ('syr', 'syr', 122),
                    ('syrisch', 'syr', 122), ('syriac', 'syr', 122), ('сирийский', 'syr', 122), ('сирійська', 'syr', 122), ('tg', 'tg', 123), ('tadschikisch', 'tg', 123),
                    ('tajik', 'tg', 123), ('таджикский', 'tg', 123), ('таджицька', 'tg', 123), ('ta', 'ta', 124), ('tamil', 'ta', 124), ('тамильский', 'ta', 124),
                    ('тамільська', 'ta', 124), ('tt', 'tt', 125), ('tatarisch', 'tt', 125), ('tatar', 'tt', 125), ('татарский', 'tt', 125), ('татарська', 'tt', 125),
                    ('te', 'te', 126), ('telugu', 'te', 126), ('телугу', 'te', 126), ('th', 'th', 127), ('thailändisch', 'th', 127), ('thai', 'th', 127),
                    ('тайский', 'th', 127), ('тайська', 'th', 127), ('bo', 'bo', 128), ('tibetisch', 'bo', 128), ('tibetan', 'bo', 128), ('тибетский', 'bo', 128),
                    ('тибетська', 'bo', 128), ('ti', 'ti', 129), ('tigrinya', 'ti', 129), ('тигринья', 'ti', 129), ('cs', 'cs', 130), ('tschechisch', 'cs', 130),
                    ('czech', 'cs', 130), ('чешский', 'cs', 130), ('чеська', 'cs', 130), ('ce', 'ce', 131), ('tschetschenisch', 'ce', 131), ('chechen', 'ce', 131),
                    ('чеченский', 'ce', 131), ('чеченська', 'ce', 131), ('cv', 'cv', 132), ('tschuwaschisch', 'cv', 132), ('chuvash', 'cv', 132), ('чувашский', 'cv', 132),
                    ('чуваська', 'cv', 132), ('tn', 'tn', 133), ('tswana', 'tn', 133), ('тсвана', 'tn', 133), ('tr', 'tr', 134), ('türkisch', 'tr', 134),
                    ('turkish', 'tr', 134), ('турецкий', 'tr', 134), ('турецька', 'tr', 134), ('tk', 'tk', 135), ('türkmenisch', 'tk', 135), ('turkmen', 'tk', 135),
                    ('туркменский', 'tk', 135), ('туркменська', 'tk', 135), ('turkmenisch', 'tk', 135), ('tyv', 'tyv', 136), ('tuwinisch', 'tyv', 136), ('tuvinian', 'tyv', 136),
                    ('тувинский', 'tyv', 136), ('тувинська', 'tyv', 136), ('udm', 'udm', 137), ('udmurtisch', 'udm', 137), ('udmurt', 'udm', 137), ('удмуртский', 'udm', 137),
                    ('удмуртська', 'udm', 137), ('ug', 'ug', 138), ('uigurisch', 'ug', 138), ('uyghur', 'ug', 138), ('уйгурский', 'ug', 138), ('уйгурська', 'ug', 138),
                    ('uk', 'uk', 139), ('ukrainisch', 'uk', 139), ('ukrainian', 'uk', 139), ('украинский', 'uk', 139), ('українська', 'uk', 139), ('hu', 'hu', 140),
                    ('ungarisch', 'hu', 140), ('hungarian', 'hu', 140), ('венгерский', 'hu', 140), ('угорська', 'hu', 140), ('ur', 'ur', 141), ('urdu', 'ur', 141),
                    ('урду', 'ur', 141), ('uz', 'uz', 142), ('usbekisch', 'uz', 142), ('uzbek', 'uz', 142), ('узбекский', 'uz', 142), ('узбецька', 'uz', 142),
                    ('vi', 'vi', 143), ('vietnamesisch', 'vi', 143), ('vietnamese', 'vi', 143), ('вьетнамский', 'vi', 143), ('вʼєтнамська', 'vi', 143), ('cy', 'cy', 144),
                    ('walisisch', 'cy', 144), ('welsh', 'cy', 144), ('валлийский', 'cy', 144), ('валлійська', 'cy', 144), ('be', 'be', 145), ('weißrussisch', 'be', 145),
                    ('belarusian', 'be', 145), ('белорусский', 'be', 145), ('білоруська', 'be', 145), ('belarussisch', 'be', 145), ('belarussian', 'be', 145), ('fy', 'fy', 146),
                    ('westfriesisch', 'fy', 146), ('western frisian', 'fy', 146), ('западнофризский', 'fy', 146), ('західнофризька', 'fy', 146), ('wo', 'wo', 147), ('wolof', 'wo', 147),
                    ('волоф', 'wo', 147), ('xh', 'xh', 148), ('xhosa', 'xh', 148), ('коса', 'xh', 148), ('кхоса', 'xh', 148), ('yo', 'yo', 149),
                    ('yoruba', 'yo', 149), ('йоруба', 'yo', 149), ('ckb', 'ckb', 150), ('zentralkurdisch', 'ckb', 150), ('central kurdish', 'ckb', 150), ('центральнокурдский', 'ckb', 150),
                    ('центральнокурдська', 'ckb', 150), ('zu', 'zu', 151), ('zulu', 'zu', 151), ('зулу', 'zu', 151), ('зулуська', 'zu', 151);

                -- Languages with the same codes are merged into the one with the most records.
                CREATE TEMP TABLE converted_languages ON COMMIT DROP AS
                SELECT converted.language_id, converted.codes,
                       first_value(converted.language_id) OVER (PARTITION BY converted.codes ORDER BY converted.records DESC, converted.language_id) AS kept_id
                FROM (
                    SELECT l.language_id,
                           (SELECT count(*) FROM public.records AS r WHERE r.language_id = l.language_id) AS records,
                           (SELECT string_agg(parts.code, '/' ORDER BY parts.position, parts.code COLLATE "C")
                            FROM (
                                SELECT DISTINCT
                                       CASE WHEN known.code IS NOT NULL THEN known.code
                                            WHEN lower(btrim(part)) ~ '^(mus|муз|instr|инстр|інстр)' THEN 'zxx'
                                            ELSE btrim(part) END AS code,
                                       CASE WHEN known.code IS NOT NULL THEN known.position
                                            WHEN lower(btrim(part)) ~ '^(mus|муз|instr|инстр|інстр)' THEN 0
                                            ELSE 2147483647 END AS position
                                FROM regexp_split_to_table(l.name, '[/,;]') AS part
                                LEFT JOIN language_codes AS known ON known.name = lower(btrim(part))
                                WHERE btrim(part) <> '') AS parts) AS codes
                    FROM public.languages AS l) AS converted
                WHERE converted.codes IS NOT NULL;

                UPDATE public.records AS r SET language_id = c.kept_id
                FROM converted_languages AS c
                WHERE r.language_id = c.language_id AND c.language_id <> c.kept_id;

                DELETE FROM public.languages AS l USING converted_languages AS c
                WHERE l.language_id = c.language_id AND c.language_id <> c.kept_id;

                UPDATE public.languages AS l SET name = c.codes
                FROM converted_languages AS c
                WHERE l.language_id = c.language_id AND l.name <> c.codes;

                -- The single languages of the combinations are needed to filter by them.
                INSERT INTO public.languages (language_id, name)
                SELECT gen_random_uuid(), single.code
                FROM (SELECT DISTINCT regexp_split_to_table(codes, '/') AS code FROM converted_languages) AS single
                WHERE NOT EXISTS (SELECT 1 FROM public.languages AS l WHERE l.name = single.code);

                DROP TABLE converted_languages;
                DROP TABLE language_codes;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TEMP TABLE language_names (code text PRIMARY KEY, name text NOT NULL) ON COMMIT DROP;
                INSERT INTO language_names (code, name) VALUES
                    ('zxx', 'Musik'), ('und', 'Unbekannt'), ('ab', 'Abchasisch'), ('ady', 'Adygeisch'), ('af', 'Afrikaans'), ('sq', 'Albanisch'), ('am', 'Amharisch'), ('ar', 'Arabisch'),
                    ('arc', 'Aramäisch'), ('hy', 'Armenisch'), ('az', 'Aserbaidschanisch'), ('as', 'Assamesisch'), ('av', 'Awarisch'), ('ay', 'Aymara'), ('ba', 'Baschkirisch'), ('eu', 'Baskisch'),
                    ('bn', 'Bengalisch'), ('my', 'Birmanisch'), ('bs', 'Bosnisch'), ('br', 'Bretonisch'), ('bg', 'Bulgarisch'), ('bua', 'Burjatisch'), ('ceb', 'Cebuano'), ('zh', 'Chinesisch'),
                    ('da', 'Dänisch'), ('de', 'Deutsch'), ('dv', 'Dhivehi'), ('dz', 'Dzongkha'), ('en', 'Englisch'), ('eo', 'Esperanto'), ('et', 'Estnisch'), ('ee', 'Ewe'),
                    ('fo', 'Färöisch'), ('fil', 'Filipino'), ('fi', 'Finnisch'), ('fr', 'Französisch'), ('gag', 'Gagausisch'), ('gl', 'Galicisch'), ('lg', 'Ganda'), ('ka', 'Georgisch'),
                    ('el', 'Griechisch'), ('gn', 'Guaraní'), ('gu', 'Gujarati'), ('ht', 'Haiti-Kreolisch'), ('ha', 'Haussa'), ('he', 'Hebräisch'), ('hi', 'Hindi'), ('hmn', 'Hmong'),
                    ('ig', 'Igbo'), ('id', 'Indonesisch'), ('inh', 'Inguschisch'), ('ga', 'Irisch'), ('is', 'Isländisch'), ('it', 'Italienisch'), ('sah', 'Jakutisch'), ('ja', 'Japanisch'),
                    ('jv', 'Javanisch'), ('yi', 'Jiddisch'), ('kbd', 'Kabardinisch'), ('xal', 'Kalmückisch'), ('kn', 'Kannada'), ('yue', 'Kantonesisch'), ('kaa', 'Karakalpakisch'), ('krc', 'Karatschaiisch-Balkarisch'),
                    ('kk', 'Kasachisch'), ('ca', 'Katalanisch'), ('km', 'Khmer'), ('rw', 'Kinyarwanda'), ('ky', 'Kirgisisch'), ('kv', 'Komi'), ('kg', 'Kongolesisch'), ('ko', 'Koreanisch'),
                    ('crh', 'Krimtatarisch'), ('hr', 'Kroatisch'), ('kum', 'Kumükisch'), ('ku', 'Kurdisch'), ('lo', 'Laotisch'), ('la', 'Latein'), ('lez', 'Lesgisch'), ('lv', 'Lettisch'),
                    ('ln', 'Lingala'), ('lt', 'Litauisch'), ('lb', 'Luxemburgisch'), ('mg', 'Malagasy'), ('ms', 'Malaiisch'), ('ml', 'Malayalam'), ('mt', 'Maltesisch'), ('mi', 'Māori'),
                    ('mr', 'Marathi'), ('chm', 'Mari'), ('mk', 'Mazedonisch'), ('mo', 'Moldawisch'), ('mn', 'Mongolisch'), ('ne', 'Nepalesisch'), ('nl', 'Niederländisch'), ('no', 'Norwegisch'),
                    ('hsb', 'Obersorbisch'), ('or', 'Oriya'), ('om', 'Oromo'), ('os', 'Ossetisch'), ('ps', 'Paschtu'), ('fa', 'Persisch'), ('pl', 'Polnisch'), ('pt', 'Portugiesisch'),
                    ('pa', 'Punjabi'), ('qu', 'Quechua'), ('rom', 'Romani'), ('ro', 'Rumänisch'), ('rn', 'Rundi'), ('ru', 'Russisch'), ('gd', 'Schottisch-Gälisch'), ('sv', 'Schwedisch'),
                    ('sr', 'Serbisch'), ('sn', 'Shona'), ('sd', 'Sindhi'), ('si', 'Singhalesisch'), ('sk', 'Slowakisch'), ('sl', 'Slowenisch'), ('so', 'Somali'), ('es', 'Spanisch'),
                    ('sw', 'Suaheli'), ('su', 'Sundanesisch'), ('syr', 'Syrisch'), ('tg', 'Tadschikisch'), ('ta', 'Tamil'), ('tt', 'Tatarisch'), ('te', 'Telugu'), ('th', 'Thailändisch'),
                    ('bo', 'Tibetisch'), ('ti', 'Tigrinya'), ('cs', 'Tschechisch'), ('ce', 'Tschetschenisch'), ('cv', 'Tschuwaschisch'), ('tn', 'Tswana'), ('tr', 'Türkisch'), ('tk', 'Türkmenisch'),
                    ('tyv', 'Tuwinisch'), ('udm', 'Udmurtisch'), ('ug', 'Uigurisch'), ('uk', 'Ukrainisch'), ('hu', 'Ungarisch'), ('ur', 'Urdu'), ('uz', 'Usbekisch'), ('vi', 'Vietnamesisch'),
                    ('cy', 'Walisisch'), ('be', 'Weißrussisch'), ('fy', 'Westfriesisch'), ('wo', 'Wolof'), ('xh', 'Xhosa'), ('yo', 'Yoruba'), ('ckb', 'Zentralkurdisch'), ('zu', 'Zulu');

                UPDATE public.languages AS l SET name = (
                    SELECT string_agg(coalesce(known.name, parts.code), '/' ORDER BY parts.position)
                    FROM regexp_split_to_table(l.name, '/') WITH ORDINALITY AS parts(code, position)
                    LEFT JOIN language_names AS known ON known.code = parts.code)
                WHERE l.name <> '';

                DROP TABLE language_names;
                """);
        }
    }
}
