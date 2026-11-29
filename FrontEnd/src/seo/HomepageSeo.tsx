import { useEffect } from 'react';

const homepageTitle = 'EMG & JUZOR ERP | نظام إدارة شركات المقاولات';
const homepageDescription =
  'منظومة EMG & JUZOR لإدارة المشروعات الهندسية والمقاولات والحسابات والتوريدات والموردين والمقاولين والمستخلصات والتقارير المالية.';
const homepageUrl = 'https://emg-juzor.online/';
const homepageImage = 'https://emg-juzor.online/emg-logo-3d.png';

const metaDefinitions = [
  { attribute: 'name', value: 'description', content: homepageDescription },
  { attribute: 'name', value: 'author', content: 'EMG & JUZOR' },
  { attribute: 'property', value: 'og:type', content: 'website' },
  { attribute: 'property', value: 'og:title', content: homepageTitle },
  { attribute: 'property', value: 'og:description', content: homepageDescription },
  { attribute: 'property', value: 'og:url', content: homepageUrl },
  { attribute: 'property', value: 'og:image', content: homepageImage },
  { attribute: 'property', value: 'og:site_name', content: 'EMG & JUZOR' },
  { attribute: 'name', value: 'twitter:card', content: 'summary' },
  { attribute: 'name', value: 'twitter:title', content: homepageTitle },
  { attribute: 'name', value: 'twitter:description', content: homepageDescription },
  { attribute: 'name', value: 'twitter:image', content: homepageImage }
] as const;

export default function HomepageSeo() {
  useEffect(() => {
    const previousTitle = document.title;
    const created: HTMLElement[] = [];

    document.head.querySelectorAll('[data-emg-homepage-seo]').forEach((element) => element.remove());
    document.title = homepageTitle;

    for (const definition of metaDefinitions) {
      const element = document.createElement('meta');
      element.setAttribute(definition.attribute, definition.value);
      element.setAttribute('content', definition.content);
      element.setAttribute('data-emg-homepage-seo', 'true');
      document.head.appendChild(element);
      created.push(element);
    }

    const canonical = document.createElement('link');
    canonical.setAttribute('rel', 'canonical');
    canonical.setAttribute('href', homepageUrl);
    canonical.setAttribute('data-emg-homepage-seo', 'true');
    document.head.appendChild(canonical);
    created.push(canonical);

    const structuredData = document.createElement('script');
    structuredData.type = 'application/ld+json';
    structuredData.setAttribute('data-emg-homepage-seo', 'true');
    structuredData.text = JSON.stringify({
      '@context': 'https://schema.org',
      '@type': 'WebSite',
      name: 'EMG & JUZOR',
      alternateName: 'EMG Construction ERP',
      url: homepageUrl
    });
    document.head.appendChild(structuredData);
    created.push(structuredData);

    return () => {
      created.forEach((element) => element.remove());
      document.title = previousTitle;
    };
  }, []);

  return null;
}
