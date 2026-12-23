import { useState } from 'react';
import { Link } from 'react-router-dom';
import { API_BASE_URL } from '../lib/api';
import { Notice, useTitle } from '../components/ui';
import { Icon } from '../components/Icon';
import { BOARD_ITEMS, MatchBoard, type BoardItem } from '../components/MatchBoard';

export function LandingPage() {
  useTitle('Lost and found');
  const [item, setItem] = useState<BoardItem>(BOARD_ITEMS[0]);
  return (
    <>
      <section className="hero" aria-labelledby="hero-h">
        <div className="hero-copy">
          <h1 id="hero-h" className="hero-title">
            <span className="sr-only">Lost something? Someone may have found it.</span>
            <span aria-hidden="true">
              Lost your<br />
              <span key={item.id} className="hero-word">{item.word}?</span>
            </span>
          </h1>
          <p className="hero-sub" aria-hidden="true">Someone may have found {item.them}.</p>
          <p className="lede">
            FindBack keeps lost reports and found reports in one place and compares them. When two look alike, both
            people are told, and they decide whether to get in touch. Free, and your number never goes on a listing.
          </p>
          <div className="hero-actions">
            <Link to="/register?next=/report/lost/new" className="big-tag lost">
              <strong>I lost something</strong>
              <span>Describe it once. We check every found report against it.</span>
            </Link>
            <Link to="/register?next=/report/found/new" className="big-tag found">
              <strong>I found something</strong>
              <span>Say what you found and where it is now.</span>
            </Link>
          </div>
          <div className="hero-more">
            <Link to="/register?next=/search" className="btn btn-outline">
              <Icon name="search" size={18} />Search the register
            </Link>
            <p>Already have an account? <Link to="/sign-in">Sign in</Link></p>
          </div>
        </div>
        <MatchBoard onItem={setItem} />
      </section>

      <section className="route-section" aria-labelledby="route-h">
        <h2 id="route-h" className="section-title">From &ldquo;where is it?&rdquo; to &ldquo;got it back&rdquo;</h2>
        <ol className="route">
          <li className="stop">
            <span className="stop-n" aria-hidden="true">1</span>
            <h3>You file a report</h3>
            <p>What it is, a short description, the day and roughly where. Brand, colour and stickers make a real difference.</p>
            <p className="stop-who"><strong>Who sees it:</strong> signed-in people see the description and photos. Your name, email and phone stay private.</p>
          </li>
          <li className="stop">
            <span className="stop-n" aria-hidden="true">2</span>
            <h3>Found reports are checked</h3>
            <p>Reports of the other kind from around the same time, in the same or a related category, are compared on wording, place, date and details.</p>
            <p className="stop-who"><strong>Who sees it:</strong> nobody. Serial and ID numbers are compared in scrambled form.</p>
          </li>
          <li className="stop">
            <span className="stop-n" aria-hidden="true">3</span>
            <h3>You both see why they look alike</h3>
            <p>Same category, found two days later, 300&nbsp;m apart, same brand. Mark it &ldquo;could be it&rdquo; or &ldquo;not it&rdquo;.</p>
            <p className="stop-who"><strong>Who sees it:</strong> just the two of you, each with the reasons.</p>
          </li>
          <li className="stop">
            <span className="stop-n" aria-hidden="true">4</span>
            <h3>A claim is checked, then you talk</h3>
            <p>Whoever has the item asks about a detail they kept off the listing, then accepts or declines.</p>
            <p className="stop-who"><strong>Who sees it:</strong> only after accepting do you see each other&rsquo;s name and contact.</p>
          </li>
        </ol>
      </section>

      <section className="promises" aria-labelledby="promises-h">
        <h2 id="promises-h" className="section-title">What FindBack never does</h2>
        <dl className="rules-list">
          <div><dt>Put your contact details on a listing</dt><dd>Names, emails and phone numbers stay private until a claim is accepted.</dd></div>
          <div><dt>Track where you are</dt><dd>You type a place or pick one from a list. Location data inside photos is removed on upload.</dd></div>
          <div><dt>Decide who owns something</dt><dd>A suggested match means two descriptions are similar. The person holding the item decides.</dd></div>
          <div><dt>Ask for money</dt><dd>Nobody should ask you to pay to get an item back. Report it if they do.</dd></div>
        </dl>
      </section>

      <section className="closing" aria-labelledby="closing-h">
        <h2 id="closing-h">A report takes about five minutes.</h2>
        <p>Edit it, add photos later or take it down whenever you like.</p>
        <div className="row">
          <Link to="/register?next=/report/lost/new" className="btn btn-lost">Report a lost item</Link>
          <Link to="/register?next=/report/found/new" className="btn btn-found">Report a found item</Link>
          <Link to="/how-it-works">How it works and safety</Link>
        </div>
      </section>
    </>
  );
}

export function HowItWorksPage() {
  useTitle('How it works and safety');
  return (
    <article className="page-narrow stack prose">
      <h1>How FindBack works</h1>
      <p>FindBack is a register of lost and found reports. It handles information, not items: nothing is collected, stored or posted by FindBack.</p>

      <h2>Suggested matches</h2>
      <p>
        When a report is filed or edited, it is compared with open reports of the other kind in the same or a related category,
        from a window of about a month around the date. Each pair is scored on five things: category, description wording, place,
        date and details such as colour or brand. Pairs above a set level are shown to both reporters with the reasons.
      </p>
      <p>
        If both reports carry the same serial number, IMEI or document number, the pair goes to the top of the list. Those numbers are
        stored in a scrambled form that cannot be read back, and nobody else ever sees them.
      </p>
      <Notice tone="warn" title="A suggestion is not proof">
        Two black wallets lost in the same library on the same day look identical on paper. Always check details that are not on the listing.
      </Notice>

      <h2>Claims</h2>
      <p>
        If a found report might be yours, submit a claim and answer the finder's questions about things that are not in the listing: what is inside, a scratch,
        an engraving. If you know the serial or document number, the finder learns only whether it matches. The finder accepts or rejects.
        After acceptance you can write to each other here, and each sees only the contact details the other chose to share.
      </p>

      <h2>Handing over safely</h2>
      <ul>
        <li>Meet somewhere public, or leave the item at an official lost-property desk.</li>
        <li>The person who receives the item shows a hand-over code on their claim page, and the other enters it. Show it only when you meet.</li>
        <li>Never send money or gift cards to get something back.</li>
        <li>Never share passwords, PINs or full card numbers in a claim.</li>
        <li>If a listing or a claim looks like a scam, use "Report a problem" on the listing or "Report this claim" on the claim.</li>
      </ul>

      <h2>What FindBack does not do</h2>
      <p>It does not decide who owns anything, contact the police, store items, deliver items or handle payments or rewards.</p>
    </article>
  );
}

export function PrivacyPage() {
  useTitle('Privacy');
  return (
    <article className="page-narrow stack prose">
      <h1>Privacy in short</h1>
      <ul>
        <li>We keep your name, email address and phone number to run your account. They are not shown on listings.</li>
        <li>When a claim between you and another person is accepted, they see your name and only the contact details you chose to share.</li>
        <li>Only the two of you can read your messages. Moderators can read them if one of you reports the claim.</li>
        <li>Reports hold what you type and the photos you add. Location data inside photos is removed when they are uploaded.</li>
        <li>We do not track your location and we do not use advertising or analytics trackers.</li>
        <li>Serial, IMEI and document numbers are stored only in a form that cannot be turned back into the number.</li>
        <li>You can edit, withdraw or delete reports at any time, and delete your account from the Account page.</li>
        <li>FindBack does not allow its content to be used for AI training or data mining. Automated crawlers are blocked.</li>
      </ul>
      <p>
        <a href={`${API_BASE_URL}/privacy`}>Read the full privacy notice</a> · <a href={`${API_BASE_URL}/account-deletion`}>Delete an account without signing in</a>
      </p>
    </article>
  );
}

export function NotFoundPage() {
  useTitle('Not found');
  return (
    <div className="page-narrow stack">
      <h1>Nothing here. Maybe it got lost too.</h1>
      <p>The link may be old, or the report may have been closed or deleted.</p>
      <p><Link to="/">Go to the start page</Link></p>
    </div>
  );
}
