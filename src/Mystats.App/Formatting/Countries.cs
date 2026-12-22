using System.Globalization;

namespace Mystats.App.Formatting;

/// <summary>A country on the globe.</summary>
/// <param name="Code">ISO 3166-1 alpha-2 code.</param>
/// <param name="Name">Its name in Portuguese.</param>
/// <param name="Latitude">Degrees north of the middle of its largest piece of land.</param>
/// <param name="Longitude">Degrees east of it.</param>
public sealed record Country(string Code, string Name, double Latitude, double Longitude);

/// <summary>
/// The countries by their ISO code: the name (Unicode CLDR) and a point in the middle of each (Natural Earth, public domain).
/// </summary>
public static class Countries
{
    private static readonly Dictionary<string, Country> ByCode = Read();

    /// <summary>Every country known.</summary>
    public static IReadOnlyCollection<Country> All => ByCode.Values;

    /// <summary>The country of a code, or <c>null</c> for one that is not a place (Tor, unknown).</summary>
    public static Country? Find(string code) => ByCode.GetValueOrDefault(code);

    /// <summary>What to call a code on screen.</summary>
    public static string NameOf(string code) => Find(code)?.Name ?? (code == "T1" ? "Rede Tor" : "Origem desconhecida");

    private static Dictionary<string, Country> Read() => Table
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(line => line.Split(' ', 4))
        .Select(p => new Country(p[0], p[3], double.Parse(p[1], CultureInfo.InvariantCulture), double.Parse(p[2], CultureInfo.InvariantCulture)))
        .ToDictionary(c => c.Code, StringComparer.Ordinal);

    // code, latitude, longitude, name
    private const string Table = """
        AD 42.5 1.6 Andorra
        AE 23.9 54.3 Emirados Árabes Unidos
        AF 33.8 65.9 Afeganistão
        AG 17.1 -61.8 Antígua e Barbuda
        AI 18.2 -63.1 Anguila
        AL 41.1 20.1 Albânia
        AM 40.3 44.9 Armênia
        AO -12.3 17.6 Angola
        AQ -84.7 83.0 Antártida
        AR -34.5 -64.7 Argentina
        AS -14.3 -170.7 Samoa Americana
        AT 47.6 14.1 Áustria
        AU -25.6 134.2 Austrália
        AW 12.5 -70.0 Aruba
        AX 60.2 19.9 Ilhas Aland
        AZ 40.3 47.7 Azerbaijão
        BA 44.2 17.8 Bósnia e Herzegovina
        BB 13.2 -59.6 Barbados
        BD 23.9 90.2 Bangladesh
        BE 50.6 4.6 Bélgica
        BF 12.3 -1.8 Burquina Faso
        BG 42.8 25.2 Bulgária
        BH 26.0 50.5 Barein
        BI -3.4 29.9 Burundi
        BJ 9.6 2.3 Benin
        BL 17.9 -62.8 São Bartolomeu
        BM 32.3 -64.8 Bermudas
        BN 4.5 114.6 Brunei
        BO -16.7 -64.7 Bolívia
        BQ 12.2 -68.3 Caribe Neerlandês
        BR -10.7 -53.2 Brasil
        BS 24.7 -78.0 Bahamas
        BT 27.4 90.4 Butão
        BW -22.2 23.8 Botsuana
        BY 53.5 28.0 Bielorrússia
        BZ 17.2 -88.7 Belize
        CA 58.6 -99.0 Canadá
        CC -12.2 96.8 Ilhas Cocos (Keeling)
        CD -2.9 23.6 Congo - Kinshasa
        CF 6.6 20.5 República Centro-Africana
        CG -0.8 15.2 República do Congo
        CH 46.8 8.2 Suíça
        CI 7.6 -5.6 Costa do Marfim
        CK -21.2 -159.8 Ilhas Cook
        CL -34.4 -70.9 Chile
        CM 5.7 12.7 Camarões
        CN 36.8 103.3 China
        CO 3.9 -73.1 Colômbia
        CR 10.0 -84.2 Costa Rica
        CU 21.6 -78.9 Cuba
        CV 15.1 -23.6 Cabo Verde
        CW 12.2 -69.0 Curaçao
        CX -10.5 105.7 Ilha Christmas
        CY 34.9 33.0 Chipre
        CZ 49.7 15.3 Tchéquia
        DE 51.0 10.4 Alemanha
        DJ 11.7 42.6 Djibuti
        DK 56.2 9.3 Dinamarca
        DM 15.4 -61.4 Dominica
        DO 18.9 -70.5 República Dominicana
        DZ 28.1 2.6 Argélia
        EC -1.4 -78.4 Equador
        EE 58.7 25.8 Estônia
        EG 26.5 29.9 Egito
        EH 24.2 -12.3 Saara Ocidental
        ER 15.4 38.8 Eritreia
        ES 40.4 -3.6 Espanha
        ET 8.6 39.6 Etiópia
        FI 64.3 26.2 Finlândia
        FJ -17.8 178.0 Fiji
        FK -51.7 -58.8 Ilhas Malvinas
        FM 6.9 158.2 Micronésia
        FO 62.2 -6.9 Ilhas Faroé
        FR 46.6 2.5 França
        GA -0.6 11.8 Gabão
        GB 53.8 -2.4 Reino Unido
        GD 12.1 -61.7 Granada
        GE 42.2 43.5 Geórgia
        GF 4.0 -53.0 Guiana Francesa
        GG 49.5 -2.6 Guernsey
        GH 7.9 -1.2 Gana
        GI 36.1 -5.4 Gibraltar
        GL 73.1 -41.8 Groenlândia
        GM 13.5 -15.4 Gâmbia
        GN 10.4 -10.9 Guiné
        GP 16.2 -61.5 Guadalupe
        GQ 1.6 10.5 Guiné Equatorial
        GR 39.5 22.6 Grécia
        GS -54.4 -36.7 Ilhas Geórgia do Sul
        GT 15.7 -90.4 Guatemala
        GU 13.4 144.8 Guam
        GW 12.1 -14.9 Guiné-Bissau
        GY 4.8 -59.0 Guiana
        HK 22.4 114.1 Hong Kong
        HM -53.1 73.5 Ilhas Heard e McDonald
        HN 14.8 -86.6 Honduras
        HR 45.2 16.4 Croácia
        HT 18.9 -72.7 Haiti
        HU 47.2 19.4 Hungria
        ID -0.2 114.0 Indonésia
        IE 53.2 -8.1 Irlanda
        IL 31.5 35.0 Israel
        IM 54.2 -4.5 Ilha de Man
        IN 22.8 79.5 Índia
        IO -7.3 72.4 Território Britânico do Índico
        IQ 33.0 43.8 Iraque
        IR 32.5 54.4 Irã
        IS 65.0 -18.6 Islândia
        IT 43.5 12.3 Itália
        JE 49.2 -2.1 Jersey
        JM 18.2 -77.3 Jamaica
        JO 31.2 36.8 Jordânia
        JP 36.6 137.9 Japão
        KE 0.6 37.8 Quênia
        KG 41.5 74.5 Quirguistão
        KH 12.7 104.9 Camboja
        KI 1.9 -157.4 Quiribati
        KM -11.7 43.3 Comores
        KN 17.3 -62.7 São Cristóvão e Névis
        KP 40.1 127.2 Coreia do Norte
        KR 36.5 127.9 Coreia do Sul
        KW 29.3 47.6 Kuwait
        KY 19.3 -81.3 Ilhas Cayman
        KZ 48.4 67.2 Cazaquistão
        LA 18.5 103.8 Laos
        LB 33.9 35.9 Líbano
        LC 13.9 -61.0 Santa Lúcia
        LI 47.1 9.5 Liechtenstein
        LK 7.6 80.7 Sri Lanka
        LR 6.5 -9.3 Libéria
        LS -29.6 28.2 Lesoto
        LT 55.3 23.9 Lituânia
        LU 49.8 6.1 Luxemburgo
        LV 56.9 24.9 Letônia
        LY 27.0 18.1 Líbia
        MA 29.8 -8.7 Marrocos
        MC 43.8 7.4 Mônaco
        MD 47.2 28.5 Moldávia
        ME 42.8 19.2 Montenegro
        MF 18.1 -63.1 São Martinho
        MG -19.3 46.7 Madagascar
        MH 7.1 171.2 Ilhas Marshall
        MK 41.6 21.7 Macedônia do Norte
        ML 17.3 -3.6 Mali
        MM 21.1 96.5 Mianmar (Birmânia)
        MN 47.0 103.1 Mongólia
        MO 22.2 113.5 Macau
        MP 15.2 145.7 Ilhas Marianas do Norte
        MQ 14.7 -61.0 Martinica
        MR 20.2 -10.4 Mauritânia
        MS 16.7 -62.2 Montserrat
        MT 35.9 14.4 Malta
        MU -20.3 57.6 Maurício
        MV 4.2 73.5 Maldivas
        MW -13.2 34.3 Malaui
        MX 23.9 -102.2 México
        MY 3.6 114.7 Malásia
        MZ -17.2 35.6 Moçambique
        NA -22.1 17.2 Namíbia
        NC -21.3 165.5 Nova Caledônia
        NE 17.4 9.3 Níger
        NF -29.1 167.9 Ilha Norfolk
        NG 9.6 8.1 Nigéria
        NI 12.8 -85.0 Nicarágua
        NL 52.3 5.6 Países Baixos
        NO 63.8 12.2 Noruega
        NP 28.3 83.9 Nepal
        NR -0.5 166.9 Nauru
        NU -19.0 -169.9 Niue
        NZ -43.9 170.6 Nova Zelândia
        OM 20.6 56.1 Omã
        PA 8.5 -80.1 Panamá
        PE -9.1 -74.4 Peru
        PF -17.7 -149.4 Polinésia Francesa
        PG -6.6 144.2 Papua-Nova Guiné
        PH 15.9 121.4 Filipinas
        PK 29.9 69.2 Paquistão
        PL 52.1 19.4 Polônia
        PM 46.9 -56.3 São Pedro e Miquelão
        PN -24.4 -128.3 Ilhas Pitcairn
        PR 18.2 -66.5 Porto Rico
        PS 31.9 35.2 Palestina
        PT 39.7 -8.0 Portugal
        PW 7.5 134.6 Palau
        PY -23.2 -58.4 Paraguai
        QA 25.3 51.2 Catar
        RE -21.1 55.5 Reunião
        RO 45.8 25.0 Romênia
        RS 44.2 20.8 Sérvia
        RU 65.9 95.5 Rússia
        RW -2.0 29.9 Ruanda
        SA 24.1 44.7 Arábia Saudita
        SB -9.6 160.2 Ilhas Salomão
        SC -4.7 55.5 Seicheles
        SD 16.0 29.9 Sudão
        SE 62.4 16.2 Suécia
        SG 1.4 103.8 Singapura
        SH -16.0 -5.7 Santa Helena
        SI 46.1 14.8 Eslovênia
        SJ 78.0 16.0 Svalbard e Jan Mayen
        SK 48.7 19.5 Eslováquia
        SL 8.6 -11.8 Serra Leoa
        SM 43.9 12.5 San Marino
        SN 14.4 -14.5 Senegal
        SO 4.7 45.7 Somália
        SR 4.1 -55.9 Suriname
        SS 7.3 30.3 Sudão do Sul
        ST 0.2 6.6 São Tomé e Príncipe
        SV 13.7 -88.9 El Salvador
        SX 18.1 -63.1 Sint Maarten
        SY 35.0 38.5 Síria
        SZ -26.6 31.5 Essuatíni
        TC 21.8 -71.7 Ilhas Turcas e Caicos
        TD 15.3 18.6 Chade
        TF -49.3 69.5 Terras Austrais Francesas
        TG 8.5 1.0 Togo
        TH 15.1 101.0 Tailândia
        TJ 38.5 71.0 Tadjiquistão
        TK -9.2 -171.8 Tokelau
        TL -8.8 125.9 Timor-Leste
        TM 39.1 59.4 Turcomenistão
        TN 34.1 9.6 Tunísia
        TO -21.2 -175.2 Tonga
        TR 39.1 35.4 Turquia
        TT 10.4 -61.3 Trinidad e Tobago
        TV -8.5 179.2 Tuvalu
        TW 23.7 121.0 Taiwan
        TZ -6.3 34.8 Tanzânia
        UA 49.2 31.3 Ucrânia
        UG 1.3 32.4 Uganda
        US 39.9 -98.8 Estados Unidos
        UY -32.8 -56.0 Uruguai
        UZ 41.8 63.3 Uzbequistão
        VA 41.9 12.4 Cidade do Vaticano
        VC 13.3 -61.2 São Vicente e Granadinas
        VE 7.1 -66.2 Venezuela
        VG 18.4 -64.6 Ilhas Virgens Britânicas
        VI 17.7 -64.8 Ilhas Virgens Americanas
        VN 16.5 106.3 Vietnã
        VU -15.2 166.8 Vanuatu
        WF -14.3 -178.1 Wallis e Futuna
        WS -13.6 -172.4 Samoa
        XK 42.6 20.9 Kosovo
        YE 15.9 47.5 Iêmen
        YT -12.8 45.2 Mayotte
        ZA -29.0 25.2 África do Sul
        ZM -13.5 27.8 Zâmbia
        ZW -19.0 29.9 Zimbábue
        """;
}
