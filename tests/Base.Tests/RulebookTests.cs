using System.Reflection;
using System.Text.RegularExpressions;

namespace Base.Tests;

/// <summary>The rulebook itself: numbers are well formed and unique, every test it names exists, and every number cited in the code is a rule.</summary>
public partial class RulebookTests
{
    private static readonly string[] Areas = ["CODE", "DATA", "AUTH", "SEC", "OPS", "CONTRACT", "AI", "SHELL", "FORM", "LIST", "DIALOG", "COLOR", "MOBILE", "A11Y", "I18N", "KIT", "TEST", "DOC"];

    [GeneratedRegex(@"^- \*\*([A-Z0-9]+-\d\d) \((MUST|SHOULD|MAY|withdrawn)\)\*\* (.+)$", RegexOptions.Multiline)]
    private static partial Regex RuleLine();

    [GeneratedRegex(@"`([A-Za-z]+Tests\.[A-Za-z0-9_]+)`")]
    private static partial Regex TestName();

    /// <summary>
    /// Tests of 0.x that docs/RULES.md still names and that went with the 0.x HTTP layer (the JSON endpoints and their guard, 1.0 step 7c): each names the test of 1.0 that proves the same protection
    /// against a page, a service or a door. A name here that RULES.md no longer cites is to be deleted from the list (the next test says so); the counterpart must exist.
    /// </summary>
    private static readonly Dictionary<string, string> Retired = new(StringComparer.Ordinal)
    {
        ["AboutTests.About_describes_the_app_without_a_session_and_holds_nothing_private"] = "ContractPwaTests.About_describes_the_app_without_a_session_and_holds_nothing_private",
        ["AboutTests.About_is_limited_per_address_and_still_answers_after_the_window"] = "ContractPwaTests.About_is_limited_per_address_and_health_is_not",
        ["AboutTests.Health_tells_ok_degraded_or_down_with_the_contract_version"] = "ContractPwaTests.Health_tells_ok_degraded_or_down_with_the_contract_version",
        ["HttpTests.A_changing_request_needs_the_own_header_and_the_own_origin"] = "PageGuardTests.A_foreign_or_missing_origin_and_a_cross_site_fetch_are_refused_even_with_the_right_token",
        ["HttpTests.A_list_comes_in_pages_newest_first"] = "StartAppPageTests.The_list_comes_in_pages_by_cursor_with_the_search_and_the_filter_kept_in_the_link_to_the_next",
        ["HttpTests.A_person_sees_and_changes_only_their_own_rows"] = "StartAppPageTests.An_entry_of_another_person_is_404_for_a_read_and_for_every_write_and_stays_as_it_was",
        ["HttpTests.A_restart_of_the_server_signs_nobody_out"] = "PageGuardTests.A_restart_of_the_server_signs_nobody_out",
        ["HttpTests.Bodies_are_small"] = "PageGuardTests.A_body_over_64_KiB_is_413_declared_or_not_and_nothing_is_written",
        ["HttpTests.Errors_have_one_shape_with_a_code_and_the_wrong_fields"] = "PageGuardTests.Wrong_input_shows_the_page_again_with_each_error_at_its_field_and_the_entered_values_kept",
        ["HttpTests.Every_answer_carries_the_security_headers"] = "PageGuardTests.The_security_headers_are_on_a_page_an_error_and_a_file_and_only_files_are_cached",
        ["HttpTests.Health_tells_the_versions_and_whether_the_database_answers"] = "ContractPwaTests.Health_tells_ok_degraded_or_down_with_the_contract_version",
        ["HttpTests.Https_adds_strict_transport_and_the_host_cookie"] = "PageGuardTests.Under_https_the_cookies_carry_the_host_prefix_and_secure_and_the_plain_name_is_not_a_session",
        ["HttpTests.Instance_settings_need_the_role_admin"] = "SettingsPageTests.The_installation_settings_are_for_the_administrator_and_a_member_can_neither_read_nor_write_them",
        ["HttpTests.Over_plain_http_the_cookie_is_still_http_only_and_same_site"] = "DoorPageTests.A_sign_in_with_password_and_code_sets_the_cookie_and_leads_to_a_local_next_page",
        ["HttpTests.Settings_accept_only_known_keys_and_checked_values"] = "SettingsPageTests.The_services_refuse_unknown_keys_and_values_and_a_member_cannot_run_the_installations_service",
        ["HttpTests.Sign_out_ends_the_session_on_the_server"] = "DoorPageTests.Sign_out_ends_the_session_on_the_server_clears_the_cookie_and_leads_to_the_sign_in",
        ["HttpTests.The_api_needs_a_session_except_for_the_few_public_paths"] = "HubPageTests.The_endpoints_that_are_not_pages_are_exactly_the_list_of_raw_doors",
        ["HubSignInTests.A_callback_naming_another_issuer_or_an_error_signs_nobody_in"] = "HubPageTests.A_token_that_is_not_exactly_right_and_an_answer_with_an_error_sign_nobody_in",
        ["HubSignInTests.A_flow_that_ran_out_is_refused"] = "HubPageTests.A_wrong_state_a_missing_cookie_and_a_repeated_callback_sign_nobody_in",
        ["HubSignInTests.A_logout_token_that_is_not_exactly_right_ends_nothing"] = "HubPageTests.A_logout_token_that_is_not_exactly_right_ends_nothing_and_the_ordinary_rule_stays_everywhere_else",
        ["HubSignInTests.A_person_blocked_here_gets_no_session_from_the_hub"] = "HubPageTests.A_person_of_the_hub_is_never_joined_to_a_local_account_by_name_and_a_blocked_one_gets_no_session",
        ["HubSignInTests.A_person_of_the_hub_confirms_with_a_fresh_sign_in_there"] = "HubPageTests.A_person_of_the_hub_confirms_with_a_fresh_sign_in_there_and_the_old_session_is_replaced",
        ["HubSignInTests.A_person_of_the_hub_is_never_joined_to_a_local_account_by_name"] = "HubPageTests.A_person_of_the_hub_is_never_joined_to_a_local_account_by_name_and_a_blocked_one_gets_no_session",
        ["HubSignInTests.A_person_of_the_hub_signs_in_gets_their_own_session_and_the_role_of_the_hub"] = "HubPageTests.A_person_of_the_hub_signs_in_through_the_button_and_the_callback_gets_their_own_session_and_the_role_of_the_hub",
        ["HubSignInTests.A_role_the_app_does_not_know_means_no_access_and_creates_nobody"] = "HubPageTests.The_role_comes_from_the_hub_at_every_sign_in_and_an_unknown_role_means_no_access_and_creates_nobody",
        ["HubSignInTests.A_token_that_is_not_exactly_right_signs_nobody_in"] = "HubPageTests.A_token_that_is_not_exactly_right_and_an_answer_with_an_error_sign_nobody_in",
        ["HubSignInTests.A_wrong_state_a_missing_cookie_and_a_repeated_callback_sign_nobody_in"] = "HubPageTests.A_wrong_state_a_missing_cookie_and_a_repeated_callback_sign_nobody_in",
        ["HubSignInTests.An_app_that_does_not_allow_it_is_never_framed_even_with_a_hub"] = "HubPageTests.An_app_that_does_not_allow_it_is_never_framed_even_with_a_hub",
        ["HubSignInTests.An_embeddable_app_lets_only_the_connected_hub_frame_it"] = "HubPageTests.An_embeddable_app_lets_only_the_connected_hub_frame_it_and_about_says_so",
        ["HubSignInTests.Check_reads_the_description_of_the_hub_and_the_button_carries_its_name"] = "ConnectionsPageTests.Check_reads_the_hub_shows_its_name_on_the_page_and_says_in_words_when_it_cannot",
        ["HubSignInTests.Signing_out_in_the_app_goes_on_to_the_sign_out_of_the_hub_for_its_people_only"] = "HubPageTests.Signing_out_goes_on_to_the_sign_out_of_the_hub_for_its_people_only",
        ["HubSignInTests.The_hub_settings_refuse_unsafe_addresses_and_an_incomplete_switch_on"] = "ConnectionsPageTests.An_address_or_an_id_that_is_not_safe_is_refused_at_its_field_and_nothing_is_stored",
        ["HubSignInTests.The_logout_of_the_hub_ends_the_matching_sessions_and_a_token_works_once"] = "HubPageTests.The_logout_of_the_hub_ends_the_matching_sessions_a_token_works_once_and_needs_no_form_token",
        ["HubSignInTests.The_role_comes_from_the_hub_at_every_sign_in_and_cannot_be_set_here"] = "PeoplePageTests.The_role_of_a_person_of_the_hub_is_not_changed_here_and_the_list_says_where_they_come_from",
        ["HubSignInTests.The_secret_is_stored_encrypted_and_never_comes_back"] = "ConnectionsPageTests.A_secret_is_stored_encrypted_asks_for_a_fresh_proof_and_is_never_in_a_page_a_log_or_the_history",
        ["HubSignInTests.When_the_hub_is_away_the_own_form_still_works_and_health_says_degraded"] = "HubPageTests.When_the_hub_is_away_the_button_says_so_in_words_the_own_form_still_works_and_health_says_degraded",
        ["PeopleTests.Every_endpoint_that_manages_people_or_the_hub_declares_the_role_it_needs"] = "HubPageTests.The_endpoints_that_are_not_pages_are_exactly_the_list_of_raw_doors",
        ["PeopleTests.The_people_endpoints_need_the_role_admin_and_the_invitation_works_over_http"] = "PeoplePageTests.Every_page_and_every_post_of_the_people_needs_the_permission_a_member_gets_403_on_each",
        ["PwaTests.An_app_with_live_data_answers_a_page_without_network_with_its_offline_page"] = "ContractPwaTests.The_page_without_a_network_is_static_in_both_languages_with_the_look_under_the_build_id",
        ["PwaTests.The_service_worker_keeps_only_the_shell_and_is_named_after_the_versions"] = "ContractPwaTests.The_worker_keeps_only_the_files_under_the_build_id_and_the_offline_page_and_never_a_page",
    };

    private static IReadOnlyList<(string Id, string Level, string Text)> Rules() =>
        [.. RuleLine().Matches(Repo.Read("docs", "RULES.md")).Select(m => (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value))];

    [Fact]
    public void Rule_numbers_are_unique_well_formed_and_every_rule_says_why()
    {
        var rules = Rules();
        Assert.InRange(rules.Count, 30, 70);
        Assert.Equal(rules.Count, rules.Select(r => r.Id).Distinct().Count());
        Assert.All(rules, r => Assert.Contains(r.Id.Split('-')[0], Areas));
        Assert.All(rules, r => Assert.Contains("*Why:*", r.Text));
        // every line that looks like a rule is one (a typo in the format would silently drop it)
        Assert.Equal(Regex.Matches(Repo.Read("docs", "RULES.md"), @"^- \*\*", RegexOptions.Multiline).Count, rules.Count);
        // within an area the numbers only grow: a removed rule leaves a gap and its number is never used again (decisions 70 and 71)
        foreach (var area in rules.GroupBy(r => r.Id.Split('-')[0]))
            Assert.Equal(area.Select(r => r.Id).Order(), area.Select(r => r.Id));
    }

    [Fact]
    public void A_withdrawn_rule_keeps_its_number_names_no_test_and_is_cited_nowhere()
    {
        // a rule that is dropped stays as "withdrawn" so its number is never used again (A11Y-02, the owner's decision of 2026-11-30)
        var withdrawn = Rules().Where(r => r.Level == "withdrawn").ToArray();
        Assert.Contains(withdrawn, r => r.Id == "A11Y-02");
        Assert.All(withdrawn, r => Assert.DoesNotMatch(TestName(), r.Text));
        Assert.DoesNotContain(typeof(RuleFileTests).GetMethods(), m => m.Name == "Focus_is_visible_and_motion_can_be_switched_off");
        var cite = new Regex(@"\b(" + string.Join('|', withdrawn.Select(r => Regex.Escape(r.Id))) + @")\b");
        var hits = RuleFileTests.Files(["src", "samples", "scripts", "templates", "tests", ".github"], "*")
            .Where(f => !f.EndsWith("RulebookTests.cs", StringComparison.Ordinal) && cite.IsMatch(File.ReadAllText(f))).Select(f => Path.GetRelativePath(Repo.Root, f)).ToArray();
        Assert.True(hits.Length == 0, "a withdrawn rule is still cited:\n" + string.Join("\n", hits));
    }

    [Fact]
    public void Every_test_named_in_the_rulebook_exists()
    {
        var tests = typeof(RulebookTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => m.GetCustomAttribute<FactAttribute>() is not null).Select(m => $"{t.Name}.{m.Name}"))
            .ToHashSet();
        var named = Rules().SelectMany(r => TestName().Matches(r.Text).Select(m => (r.Id, Test: m.Groups[1].Value))).ToArray();
        Assert.True(named.Length >= 40, "the rulebook names too few tests: did its format change?");
        var missing = named.Where(n => !tests.Contains(n.Test) && !Retired.ContainsKey(n.Test)).Select(n => $"{n.Id}: {n.Test}").ToArray();
        Assert.True(missing.Length == 0, "tests named in docs/RULES.md that do not exist:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void A_retired_test_of_0x_names_a_counterpart_of_1_0_that_exists_and_is_still_cited()
    {
        var tests = typeof(RulebookTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => m.GetCustomAttribute<FactAttribute>() is not null).Select(m => $"{t.Name}.{m.Name}"))
            .ToHashSet();
        var cited = Rules().SelectMany(r => TestName().Matches(r.Text).Select(m => m.Groups[1].Value)).ToHashSet();
        Assert.All(Retired, kv =>
        {
            Assert.DoesNotContain(kv.Key, tests);                          // it is gone: a test that is still there is not retired
            Assert.Contains(kv.Value, tests);                              // and what proves the same now exists
            Assert.Contains(kv.Key, cited);                                // an entry the rulebook no longer cites is to be deleted
        });
    }

    [Fact]
    public void Every_rule_number_cited_in_the_code_is_a_rule()
    {
        var ids = Rules().Select(r => r.Id).ToHashSet();
        var cite = new Regex(@"\b(" + string.Join('|', Areas) + @")-\d\d\b");
        var unknown = new List<string>();
        foreach (var file in RuleFileTests.Files(["src", "samples", "scripts", "tools", "templates", "tests", ".github"], "*"))
            foreach (Match m in cite.Matches(File.ReadAllText(file)))
                if (!ids.Contains(m.Value)) unknown.Add($"{Path.GetRelativePath(Repo.Root, file)}: {m.Value}");
        foreach (var name in new[] { "README.md", "CLAUDE.md", "AGENTS.md" })
            foreach (Match m in cite.Matches(Repo.Read(name)))
                if (!ids.Contains(m.Value)) unknown.Add($"{name}: {m.Value}");
        Assert.True(unknown.Count == 0, "rule numbers that are not in docs/RULES.md:\n" + string.Join("\n", unknown.Distinct()));
    }
}
